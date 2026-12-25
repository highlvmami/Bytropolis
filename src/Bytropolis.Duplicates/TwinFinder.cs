using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Bytropolis.Core.Model;
using Bytropolis.Scanning;

namespace Bytropolis.Duplicates;

/// <summary>Aranacak dosya, taramada görüldüğü haliyle.</summary>
public sealed record TwinFile(string Path, long Size, long Modified, long Created, ulong FileId);

/// <summary>İçeriği bayt bayt aynı dosyalar.</summary>
/// <param name="Suggested">Kalması önerilen dosyanın sırası.</param>
/// <param name="Reason">Önerinin nedeni, metin anahtarı.</param>
public sealed record TwinGroup(long Size, IReadOnlyList<TwinFile> Files, int Suggested, string Reason)
{
    /// <summary>Bir kopya kaldığında boşalacak yer (K7).</summary>
    public long Saves => Size * (Files.Count - 1);
}

public enum TwinState { Running, Paused, Done, Canceled }

/// <summary>Özetleri saklar. Dosyanın boyutu ya da tarihi değiştiyse eski özet geçersizdir (K8).</summary>
public interface IHashCache
{
    (byte[]? Partial, byte[]? Full) Get(uint volume, ulong fileId, long size, long modified);
    void Put(uint volume, ulong fileId, long size, long modified, byte[]? partial, byte[]? full);
    void Flush();
}

/// <summary>Kopya arama (K1–K8): aynı boyut, baş ve son özeti, tam SHA-256. Boyutu tek olan dosya hiç açılmaz.</summary>
public sealed class TwinFinder(IReadOnlyList<TwinFile> files, IHashCache cache, CancellationToken cancel)
{
    private const int Edge = 64 * 1024;
    private readonly ManualResetEventSlim _go = new(true);
    private long _done;

    public TwinState State { get; private set; } = TwinState.Running;
    public long Total { get; private set; }
    public long Done => Interlocked.Read(ref _done);
    /// <summary>İçeriği okunan dosyalar; testler gereksiz okumayı buradan yakalar.</summary>
    internal HashSet<string> Opened { get; } = new(StringComparer.OrdinalIgnoreCase);

    public void Pause() { if (State == TwinState.Running) { State = TwinState.Paused; _go.Reset(); } }
    public void Resume() { if (State == TwinState.Paused) { State = TwinState.Running; _go.Set(); } }

    public Task<IReadOnlyList<TwinGroup>> RunAsync()
    {
        var result = new TaskCompletionSource<IReadOnlyList<TwinGroup>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            // İşlemci ve disk önceliği birlikte düşer; kullanıcının işi yavaşlamaz.
            SetThreadPriority(GetCurrentThread(), 0x10000);
            try
            {
                var groups = Find();
                State = TwinState.Done;
                result.SetResult(groups);
            }
            catch (OperationCanceledException) { State = TwinState.Canceled; result.SetResult([]); }
            catch (Exception e) { State = TwinState.Canceled; result.SetException(e); }
            finally
            {
                try { cache.Flush(); } catch (Exception e) when (e is System.Data.Common.DbException or IOException) { }
            }
        }) { IsBackground = true, Name = "kopya-arama" };
        thread.Start();
        return result.Task;
    }

    private List<TwinGroup> Find()
    {
        var sizes = files.Where(f => f.Size > 0).GroupBy(f => f.Size).Where(g => g.Skip(1).Any()).OrderByDescending(g => g.Key).ToList();
        Total = sizes.Sum(g => g.Key * g.Count());
        var groups = new List<TwinGroup>();
        foreach (var size in sizes)
        {
            var alive = new List<(TwinFile File, uint Volume, byte[] Edge)>();
            var seen = new HashSet<(uint, ulong)>();
            foreach (var f in size)
            {
                Wait();
                // Hard link'ler ayrı yer kaplamaz, bulut dosyası okunursa iner.
                if (Same(f) is { Links: 1 } i && seen.Add((i.Volume, i.FileId)) && Hash(f, i.Volume, full: false) is { } edge) alive.Add((f, i.Volume, edge));
                else Skip(f.Size);
            }
            foreach (var likely in alive.GroupBy(a => Convert.ToHexString(a.Edge)))
            {
                var some = likely.ToList();
                if (some.Count < 2) { Skip(size.Key); continue; }
                var equal = new Dictionary<string, List<TwinFile>>();
                foreach (var (f, volume, edge) in some)
                {
                    var full = f.Size <= Edge * 2 ? edge : Hash(f, volume, full: true);
                    if (f.Size <= Edge * 2) Skip(f.Size);
                    // Okurken değişen dosyanın özeti hiçbir şey kanıtlamaz.
                    if (full is null || Same(f) is null) continue;
                    var key = Convert.ToHexString(full);
                    if (!equal.TryGetValue(key, out var list)) equal[key] = list = [];
                    list.Add(f);
                }
                groups.AddRange(equal.Values.Where(l => l.Count > 1).Select(Suggest));
            }
        }
        return [.. groups.OrderByDescending(g => g.Saves)];
    }

    private static TwinGroup Suggest(List<TwinFile> files)
    {
        var oldest = files.Min(f => f.Created);
        var one = files.Count(f => f.Created == oldest) == 1;
        var pick = files.Where(f => f.Created == oldest).OrderBy(f => f.Path.Length).ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase).First();
        return new(files[0].Size, files, files.IndexOf(pick), one ? "twins.reason.oldest" : "twins.reason.shortest");
    }

    /// <summary>Dosya hâlâ taramadaki dosya mı?</summary>
    internal static FileIdentity? Same(TwinFile f) =>
        FileProbe.Identify(f.Path) is { } i && i.FileId == f.FileId && i.Size == f.Size && i.ModifiedUtcTicks == f.Modified && (i.Flags & (NodeFlags.CloudOnly | NodeFlags.Link | NodeFlags.Directory)) == 0 ? i : null;

    private byte[]? Hash(TwinFile f, uint volume, bool full)
    {
        var known = cache.Get(volume, f.FileId, f.Size, f.Modified);
        if ((full ? known.Full : known.Partial) is { } ready) { if (full) Skip(f.Size); return ready; }
        try
        {
            Opened.Add(f.Path);
            using var s = new FileStream(LongPath.Extend(f.Path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, full ? FileOptions.SequentialScan : FileOptions.None);
            using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[full ? 1 << 20 : Edge];
            if (full || f.Size <= Edge * 2)
                for (int n; (n = s.Read(buffer)) > 0;) { Wait(); h.AppendData(buffer, 0, n); if (full) Skip(n); }
            else
            {
                s.ReadExactly(buffer);
                h.AppendData(buffer);
                s.Position = f.Size - Edge;
                s.ReadExactly(buffer);
                h.AppendData(buffer);
            }
            var hash = h.GetHashAndReset();
            cache.Put(volume, f.FileId, f.Size, f.Modified, full ? known.Partial : hash, full ? hash : known.Full);
            return hash;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private void Skip(long bytes) => Interlocked.Add(ref _done, bytes);

    private void Wait()
    {
        cancel.ThrowIfCancellationRequested();
        if (!_go.IsSet) _go.Wait(cancel);
    }

    [DllImport("kernel32.dll")] private static extern nint GetCurrentThread();
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetThreadPriority(nint thread, int priority);
}
