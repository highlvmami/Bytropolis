using System.IO;
using Bytropolis.Core.Model;
using Bytropolis.Core.Rules;
using Bytropolis.Duplicates;
using Bytropolis.Layout;
using Bytropolis.Storage;
using Microsoft.Extensions.Logging;

namespace Bytropolis.App.City;

/// <summary>İkiz kuleler (K1–K8).</summary>
public sealed partial class CityController
{
    /// <summary>Daha küçük kopyalar listeyi doldurur ama neredeyse hiç yer kazandırmaz.</summary>
    private const int SmallestTwin = 64 * 1024;
    private const int ShownTwins = 300;

    private readonly LastCopyRule _lastCopy = new();
    private readonly HashStore _hashes;
    private TwinFinder? _finder;
    private CancellationTokenSource? _twinStop;

    private sealed class HashStore(HashCache cache) : IHashCache
    {
        public (byte[]? Partial, byte[]? Full) Get(uint volume, ulong fileId, long size, long modified) => cache.Get(volume, fileId, size, modified);
        public void Put(uint volume, ulong fileId, long size, long modified, byte[]? partial, byte[]? full) => cache.Put(volume, fileId, size, modified, partial, full);
        public void Flush() => cache.Flush();
    }

    private void WireTwins()
    {
        _bridge.On("twinsStart", _ => Post("twinsStart", StartTwins));
        _bridge.On("twinsPause", _ => { _finder?.Pause(); SendTwins(); });
        _bridge.On("twinsResume", _ => { _finder?.Resume(); SendTwins(); });
        _bridge.On("twinsCancel", _ => _twinStop?.Cancel());
        _bridge.On("twinsClear", _ => Post("twinsClear", () => { StopTwins(); SendTwins(); }));
        _bridge.On("twinsAdd", p => { var (g, keep) = (p.GetProperty("group").GetInt32(), p.GetProperty("keep").GetInt32()); Post("twinsAdd", () => AddTwins(g, keep)); });
    }

    private void StartTwins()
    {
        if (_demo) { Toast("demo.only"); return; }
        if (_tree is not { } tree || _finder is not null) return;
        if (_scan is not null && _scan.Tree == tree) { Toast("twins.wait"); return; }
        List<TwinFile> files;
        lock (tree.Gate) files = TwinCandidates(tree);
        StopTwins();
        var stop = _twinStop = new();
        var finder = _finder = new(files, _hashes, stop.Token);
        _ = Task.Run(async () =>
        {
            var run = finder.RunAsync();
            while (await Task.WhenAny(run, Task.Delay(300)) != run) if (_finder == finder && finder.State == TwinState.Running) SendTwins();
            IReadOnlyList<TwinGroup> groups = [];
            try { groups = await run; }
            catch (Exception e) { _log.LogError(e, "Kopya araması durdu"); Toast("twins.failed", bad: true); }
            Post("twins-end", () =>
            {
                stop.Dispose();
                if (_finder != finder) return;
                (_finder, _twinStop) = (null, null);
                _log.LogInformation("Kopya araması {State}: {Files} aday, {Groups} grup", finder.State, files.Count, groups.Count);
                _lastCopy.Groups = groups;
                _twinsDone = finder.State == TwinState.Done;
                SendTwins();
            });
        });
        SendTwins();
    }

    private bool _twinsDone;

    /// <summary>
    /// Programların kendi verisi, proje çıktıları ve depo içleri aranmaz: oradaki kopyalar bilerek vardır,
    /// teki silinirse program ya da proje bozulur.
    /// </summary>
    private List<TwinFile> TwinCandidates(DiskTree t)
    {
        var files = OwnFiles(t, c => t.Logical(c) >= SmallestTwin).Select(c => new TwinFile(t.PathOf(c), t.Logical(c), t.Modified(c), t.Created(c), t.FileId(c)));
        // Yalnız boyutu başka bir dosyayla aynı olanların bölgesine bakılır.
        var twins = files.GroupBy(f => f.Size).Where(g => g.Skip(1).Any()).SelectMany(g => g);
        return [.. twins.Where(f => _policy.ZoneOf(f.Path).Zone == Operations.Zone.Free)];
    }

    private List<int> OwnFiles(DiskTree t, Func<int, bool> wanted)
    {
        var files = new List<int>();
        var stack = new Stack<int>([DiskTree.Root]);
        while (stack.TryPop(out var folder))
            foreach (var c in t.Children(folder))
            {
                if (t.Has(c, NodeFlags.Link | NodeFlags.CloudOnly | NodeFlags.HardLinkExtra | NodeFlags.Excluded)) continue;
                if (t.IsDirectory(c))
                {
                    if ((TagOf(t, c) & (CityFlags.Protected | CityFlags.Caution | CityFlags.Waste | CityFlags.Temporary)) == 0 && !t.Name(c).Equals(".git", StringComparison.OrdinalIgnoreCase)) stack.Push(c);
                }
                else if (wanted(c)) files.Add(c);
            }
        return files;
    }

    private void StopTwins()
    {
        _twinStop?.Cancel();
        (_finder, _twinStop, _twinsDone, _lastCopy.Groups) = (null, null, false, []);
    }

    private void SendTwins()
    {
        if (!_ready) return;
        if (_finder is { } f)
        {
            _bridge.Send("twins", new { state = f.State == TwinState.Paused ? "paused" : "running", done = f.Done, total = f.Total, groups = Array.Empty<object>(), saves = 0, buildings = Array.Empty<object>(), count = 0 });
            return;
        }
        var groups = _lastCopy.Groups;
        if (!_twinsDone || _tree is not { } t) { _bridge.Send("twins", new { state = "idle", done = 0, total = 0, groups = Array.Empty<object>(), saves = 0, buildings = Array.Empty<object>(), count = 0 }); return; }
        lock (t.Gate)
        {
            var live = groups.Select((g, i) => (Index: i, Group: g, Ids: g.Files.Select(x => t.Find(x.Path)).ToList())).Where(g => g.Ids.Count(i => i > 0) > 1).ToList();
            _bridge.Send("twins", new
            {
                state = "done", done = 1, total = 1, count = live.Count, saves = live.Sum(g => g.Group.Size * (g.Ids.Count(i => i > 0) - 1)),
                groups = live.Take(ShownTwins).Select(g => new
                {
                    key = g.Index, bytes = g.Group.Size, saves = g.Group.Size * (g.Ids.Count(i => i > 0) - 1), reason = _t[g.Group.Reason],
                    files = g.Ids.Select((id, i) => (id, i)).Where(x => x.id > 0).Select(x => new
                    {
                        id = x.id, name = t.Name(x.id), where = t.PathOf(t.Parent(x.id)), bytes = t.Allocated(x.id), category = (int)t.Category(x.id), files = 1, lastUsed = Ms(t.LastUsed(x.id)), suggested = x.i == g.Group.Suggested,
                    }),
                }),
                buildings = _index is { } index && Shown == t ? live.Take(ShownTwins).Select(g => g.Ids.Where(i => i > 0).Select(i => index.Find(t, i)).Where(b => b >= 0).Distinct()).Where(b => b.Count() > 1) : [],
            });
        }
    }

    private void AddTwins(int group, int keep)
    {
        if (_tree is not { } t || group < 0 || group >= _lastCopy.Groups.Count) return;
        List<int> ids;
        lock (t.Gate) ids = [.. _lastCopy.Groups[group].Files.Select(f => t.Find(f.Path)).Where(i => i > 0)];
        // Kalacak dosya gruptan olmalı; değilse hiçbir şey eklenmez.
        if (!ids.Remove(keep)) return;
        _basket.Remove(keep);
        var before = _basket.Count;
        AddToBasket(ids);
        if (_basket.Count > before) Toast("twins.added", args: _basket.Count - before);
    }
}
