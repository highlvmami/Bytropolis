using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using Bytropolis.Core;
using Bytropolis.Core.Model;

namespace Bytropolis.Scanning;

public enum ScanState { Running, Paused, Completed, Canceled, Failed }

public sealed record ScanOptions
{
    public required string Path { get; init; }
    /// <summary>Tam klasör yolu ya da <c>*.tmp</c>, <c>node_modules</c> gibi ad deseni.</summary>
    public IReadOnlyList<string> Excluded { get; init; } = [];
    /// <summary>0: diske göre seçilir. SSD'de işlemci sayısı kadar, dönen diskte 1.</summary>
    public int Threads { get; init; }
}

public readonly record struct ScanProgress(
    ScanState State, long Files, long Folders, long Logical, long Allocated, int Denied, string CurrentFolder, TimeSpan Elapsed, double? Estimate);

/// <summary>Tek bir tarama. Ağaç tarama sürerken büyür, okuyan taraf <see cref="DiskTree.Gate"/> kilidini kullanır.</summary>
public sealed class ScanSession
{
    private readonly ConcurrentQueue<int> _queue = new();
    private readonly ConcurrentStack<int> _stack = new();
    private readonly SemaphoreSlim _ready = new(0);
    private readonly ManualResetEventSlim _go = new(true);
    private readonly CancellationTokenSource _cancel = new();
    private readonly Stopwatch _clock = new();
    private readonly HashSet<ulong> _seen = [];
    private readonly ScanOptions _options;
    private readonly HashSet<string> _excludedPaths;
    private readonly string[] _excludedNames;
    private readonly bool _rotating;
    private int _pending, _denied;
    private long _folders;
    private volatile string _current = "";
    private ScanState _state = ScanState.Running;

    public ScanSession(ScanOptions options)
    {
        _options = options;
        Tree = new DiskTree(System.IO.Path.GetFullPath(options.Path), 1 << 16);
        Volume = Volumes.For(options.Path);
        _rotating = Volume?.SeekPenalty == true;
        _excludedPaths = options.Excluded.Where(e => e.Contains('\\')).Select(e => e.TrimEnd('\\')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _excludedNames = [.. options.Excluded.Where(e => !e.Contains('\\') && e.Trim().Length > 0)];
        IsWholeVolume = Volume is not null && string.Equals(Volume.Root.TrimEnd('\\'), Tree.RootPath, StringComparison.OrdinalIgnoreCase);
    }

    public DiskTree Tree { get; }
    public VolumeInfo? Volume { get; }
    public bool IsWholeVolume { get; }
    public int Threads => _options.Threads > 0 ? _options.Threads : _rotating ? 1 : Math.Clamp(Environment.ProcessorCount, 2, 12);

    public ScanProgress Progress
    {
        get
        {
            long files, logical, allocated;
            lock (Tree.Gate)
            {
                files = Tree.FileCount(DiskTree.Root);
                logical = Tree.Logical(DiskTree.Root);
                allocated = Tree.Allocated(DiskTree.Root);
            }
            double? estimate = IsWholeVolume && Volume!.Used > 0 ? Math.Min(0.99, (double)allocated / Volume.Used) : null;
            return new(_state, files, Interlocked.Read(ref _folders), logical, allocated, Volatile.Read(ref _denied),
                _current, _clock.Elapsed, _state == ScanState.Completed ? 1 : estimate);
        }
    }

    public void Pause() { if (_state == ScanState.Running) { _state = ScanState.Paused; _go.Reset(); _clock.Stop(); } }
    public void Resume() { if (_state == ScanState.Paused) { _state = ScanState.Running; _clock.Start(); _go.Set(); } }
    public void Cancel() { _cancel.Cancel(); _go.Set(); }

    public Task<ScanState> RunAsync() => Task.Factory.StartNew(Run, TaskCreationOptions.LongRunning);

    private ScanState Run()
    {
        _clock.Start();
        _pending = 1;
        Push(DiskTree.Root);
        var workers = new Thread[Threads];
        Exception? failure = null;
        for (var i = 0; i < workers.Length; i++)
        {
            workers[i] = new Thread(() =>
            {
                try { Work(); }
                catch (OperationCanceledException) { }
                catch (Exception e) { failure = e; _cancel.Cancel(); }
            }) { IsBackground = true, Name = $"tarama-{i}", Priority = ThreadPriority.BelowNormal };
            workers[i].Start();
        }
        foreach (var w in workers) w.Join();
        _clock.Stop();
        if (failure is null && !_cancel.IsCancellationRequested) lock (Tree.Gate) Tree.SettleHardLinks();
        _seen.Clear();
        _seen.TrimExcess();
        _state = failure is not null ? ScanState.Failed : _cancel.IsCancellationRequested ? ScanState.Canceled : ScanState.Completed;
        if (failure is not null) throw new IOException("Tarama durdu.", failure);
        return _state;
    }

    private void Push(int id)
    {
        // Dönen diskte komşu klasörler art arda okunsun diye derinlemesine, SSD'de şehir her yandan dolsun diye enlemesine.
        if (_rotating) _stack.Push(id); else _queue.Enqueue(id);
        _ready.Release();
    }

    private void Work()
    {
        using var reader = new DirectoryReader();
        var entries = new List<DiskEntry>(256);
        var token = _cancel.Token;
        while (true)
        {
            _ready.Wait(token);
            _go.Wait(token);
            int id;
            if (!(_rotating ? _stack.TryPop(out id) : _queue.TryDequeue(out id)))
            {
                // Kuyruk bitti işareti: diğer işçilere de haber ver.
                _ready.Release();
                return;
            }
            Scan(id, reader, entries);
            if (Interlocked.Decrement(ref _pending) == 0) { _ready.Release(); return; }
        }
    }

    private void Scan(int id, DirectoryReader reader, List<DiskEntry> entries)
    {
        string path;
        bool cloud;
        lock (Tree.Gate)
        {
            path = Tree.PathOf(id);
            cloud = Tree.Has(id, NodeFlags.CloudSynced);
        }
        _current = path;
        var status = reader.Read(path, entries, cloud);
        Interlocked.Increment(ref _folders);
        if (status is ReadStatus.Denied or ReadStatus.Failed)
        {
            Interlocked.Increment(ref _denied);
            lock (Tree.Gate) Tree.SetFlag(id, NodeFlags.AccessDenied);
        }
        if (entries.Count == 0) return;

        var prefix = path.EndsWith('\\') ? path : path + "\\";
        var span = CollectionsMarshal.AsSpan(entries);
        foreach (ref var e in span)
            if (IsExcluded(prefix, e.Name)) { e.Flags |= NodeFlags.Excluded; e.Logical = e.Allocated = 0; }

        int first;
        lock (Tree.Gate)
        {
            if (Volume?.TracksFileIds == true)
                foreach (ref var e in span)
                    if (!e.IsDirectory && e.FileId != 0 && !_seen.Add(e.FileId)) e.Flags |= NodeFlags.HardLinkExtra;
            first = Tree.AddChildren(id, span);
        }
        for (var i = 0; i < entries.Count; i++)
        {
            var f = entries[i].Flags;
            if ((f & NodeFlags.Directory) == 0 || (f & (NodeFlags.Link | NodeFlags.Excluded | NodeFlags.CloudOnly)) != 0) continue;
            Interlocked.Increment(ref _pending);
            Push(first + i);
        }
    }

    /// <param name="prefix">Sonunda <c>\\</c> olan klasör yolu.</param>
    public bool IsExcluded(string prefix, string name)
    {
        if (_excludedPaths.Count > 0 && _excludedPaths.Contains(prefix + name)) return true;
        foreach (var p in _excludedNames) if (FileSystemName.MatchesSimpleExpression(p, name)) return true;
        return false;
    }

    /// <summary>Yolu loga yazılabilir biçimde verir.</summary>
    public override string ToString() => $"tarama {PathMask.Path(Tree.RootPath)}, {Threads} iş parçacığı";
}
