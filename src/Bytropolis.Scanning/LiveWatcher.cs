namespace Bytropolis.Scanning;

/// <param name="Overflow">Windows olay kaçırdı; hangi klasör olduğu bilinemez, ağaç yeniden taranmalı (C6).</param>
public sealed record LiveBatch(IReadOnlyCollection<string> Paths, int Events, bool Overflow);

/// <summary>
/// Klasörü izler, olayları biriktirir. Olayın türüne güvenilmez: yalnız "bu yola bak" bilgisi toplanır,
/// ne olduğuna diskin o anki hali karar verir. Böylece yer değiştiren ve tekrar eden olaylar zararsızdır.
/// </summary>
public sealed class LiveWatcher : IDisposable
{
    /// <summary>Bundan fazla farklı yol birikmişse tek tek bakmak yeniden taramaktan pahalıdır.</summary>
    internal const int MostPaths = 100_000;

    private readonly FileSystemWatcher _watcher;
    private readonly Func<string, bool> _ignore;
    private readonly Timer _timer;
    private readonly Lock _gate = new();
    private HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);
    private int _events;
    private bool _overflow, _armed, _closed;

    /// <summary>Biriken olay var; bir kez haber verir, <see cref="Take"/> çağrılana kadar susar.</summary>
    public event Action? Ready;
    /// <summary>Klasör artık izlenemiyor (çıkarılan sürücü, silinen klasör).</summary>
    public event Action? Lost;

    public LiveWatcher(string root, Func<string, bool> ignore)
    {
        _ignore = ignore;
        _timer = new(_ => Ready?.Invoke());
        _watcher = new(root.EndsWith(':') ? root + "\\" : root)
        {
            IncludeSubdirectories = true, InternalBufferSize = 1 << 20,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite,
        };
        _watcher.Created += (_, e) => Add(e.FullPath);
        _watcher.Deleted += (_, e) => Add(e.FullPath);
        _watcher.Changed += (_, e) => Add(e.FullPath);
        _watcher.Renamed += (_, e) => { Add(e.OldFullPath); Add(e.FullPath); };
        _watcher.Error += (_, e) =>
        {
            if (e.GetException() is InternalBufferOverflowException) { lock (_gate) _overflow = true; Arm(); }
            else if (!_closed) Lost?.Invoke();
        };
        _watcher.EnableRaisingEvents = true;
    }

    /// <summary>İki haber arasındaki en kısa süre. Şehri çizmek uzun sürüyorsa artırılır.</summary>
    public TimeSpan Pace { get; set; } = TimeSpan.FromMilliseconds(700);

    internal void Add(string path)
    {
        if (_ignore(path)) return;
        lock (_gate)
        {
            _events++;
            if (_paths.Count < MostPaths) _paths.Add(path); else _overflow = true;
        }
        Arm();
    }

    private void Arm()
    {
        lock (_gate)
        {
            if (_armed || _closed) return;
            _armed = true;
            _timer.Change(Pace, Timeout.InfiniteTimeSpan);
        }
    }

    public LiveBatch Take()
    {
        lock (_gate)
        {
            var b = new LiveBatch(_paths, _events, _overflow);
            (_paths, _events, _overflow, _armed) = (new(StringComparer.OrdinalIgnoreCase), 0, false, false);
            return b;
        }
    }

    public void Dispose()
    {
        lock (_gate) _closed = true;
        _watcher.Dispose();
        _timer.Dispose();
    }
}
