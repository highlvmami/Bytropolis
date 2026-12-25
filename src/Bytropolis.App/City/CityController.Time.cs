using System.IO;
using Bytropolis.Core;
using Bytropolis.Core.Model;
using Bytropolis.Layout;
using Bytropolis.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Bytropolis.App.City;

/// <summary>Zaman makinesi (Z1–Z6). Geçmiş şehir yalnız gezilir; silme ve taşıma bugünkü şehirde yapılır.</summary>
public sealed partial class CityController
{
    private readonly SnapshotStore _snapshots;
    private DiskTree? _past;
    private Snapshot? _pastShot;
    private DateTimeOffset _lastShot;
    /// <summary>Oynatırken aynı kayıtlar art arda istenir.</summary>
    private (long Id, DiskTree Tree)? _loaded;

    private long MinFile => Math.Max(1, _settings.Current.SnapshotMinFileMb) * 1024L * 1024;

    private void WireTime()
    {
        _bridge.On("timeline", _ => Post("timeline", SendTimeline));
        _bridge.On("timeGo", p => { var id = p.GetProperty("snapshot").GetInt64(); Post("timeGo", () => GoTo(id)); });
        _bridge.On("timeNow", _ => Post("timeNow", () => { if (_past is not null) { LeavePast(); SendCity(keep: true); } }));
        _bridge.On("growth", p => { var days = Math.Clamp(p.GetProperty("days").GetInt32(), 1, 3650); Post("growth", () => SendGrowth(days)); });
    }

    private void TakeSnapshot()
    {
        if (_demo || _tree is not { } t) return;
        _lastShot = DateTimeOffset.Now;
        try
        {
            lock (t.Gate) _snapshots.Save(t, _lastShot, _volume?.Used ?? t.Allocated(DiskTree.Root), _volume?.Total ?? 0, MinFile);
            _snapshots.Thin(_lastShot, Math.Max(1, _settings.Current.SnapshotLimitMb) * 1024L * 1024);
            _log.LogInformation("Anlık görüntü {Ms:0} ms sürdü", (DateTimeOffset.Now - _lastShot).TotalMilliseconds);
            SendTimeline();
        }
        catch (Exception e) when (e is SqliteException or IOException)
        {
            _log.LogError(e, "Anlık görüntü yazılamadı");
            Toast("time.failed", bad: true);
        }
    }

    /// <summary>Örnek şehrin son bir yılı bellekte üretilir, veritabanına yazılmaz.</summary>
    private static readonly Lazy<IReadOnlyList<Snapshot>> DemoShots = new(() =>
        [.. Enumerable.Range(0, 13).Select(i => DateTimeOffset.Now.AddDays(-30 * (12 - i))).Select((at, i) => new Snapshot(i, at, Demo.CreateAt(at).Allocated(0) + 60_000_000_000, 512_000_000_000, 0))]);

    private IReadOnlyList<Snapshot> Shots() => _demo ? DemoShots.Value : _tree is { } t ? _snapshots.List(t.RootPath) : [];

    private DiskTree? TreeOf(Snapshot s)
    {
        if (_loaded is { } l && l.Id == s.Id) return l.Tree;
        if ((_demo ? Demo.CreateAt(s.At) : _snapshots.Load(s.Id)) is not { } tree) return null;
        _loaded = (s.Id, tree);
        return tree;
    }

    private void SendTimeline()
    {
        var shots = Shots();
        var total = shots.Count > 0 ? shots[^1].Total : 0;
        _bridge.Send("timeline", new
        {
            points = shots.Select(s => new { s.Id, at = s.At.ToUnixTimeMilliseconds(), s.Used, s.Total }),
            forecastDays = Forecast.DaysUntilFull(shots.Select(s => (s.At, s.Used)), total, DateTimeOffset.Now),
        });
    }

    private void GoTo(long id)
    {
        if (_tree is null || Shots().FirstOrDefault(s => s.Id == id) is not { } shot) return;
        if (TreeOf(shot) is not { } tree) { Toast("time.broken", bad: true); return; }
        SwitchTo(tree, shot);
        SendCity(keep: true);
    }

    private void LeavePast()
    {
        if (_past is not null) SwitchTo(null, null);
        _loaded = null;
    }

    /// <summary>Bakılan mahalle her iki şehirde de aynı kalır; o gün yoksa en yakın üstüne çıkılır.</summary>
    private void SwitchTo(DiskTree? past, Snapshot? shot)
    {
        var from = Shown;
        string? path = null;
        if (from is not null) lock (from.Gate) path = from.IsValid(_root) ? from.PathOf(_root) : null;
        (_past, _pastShot) = (past, shot);
        _tags.Clear();
        _root = DiskTree.Root;
        if (Shown is not { } to) return;
        lock (to.Gate) for (; path is { Length: > 0 }; path = Path.GetDirectoryName(path)) if (to.Find(path) is >= 0 and var id) { _root = id; break; }
    }

    public long HistoryBytes() => _snapshots.TotalBytes();

    public void ClearHistory()
    {
        _snapshots.Clear();
        Post("timeNow", () => { var past = _past is not null; LeavePast(); if (past) SendCity(keep: true); SendTimeline(); });
    }

    private (Snapshot Shot, Growth Growth)? GrowthSince(int days)
    {
        if (Shown is not { } now) return null;
        var end = _pastShot?.At ?? DateTimeOffset.Now;
        var older = Shots().Where(s => s.At < end && s.Id != _pastShot?.Id).ToList();
        // Tam o günün kaydı yoksa ondan önceki en yakın, o da yoksa eldeki en eski.
        if ((older.LastOrDefault(s => (end - s.At).TotalDays >= days - 0.5) ?? older.FirstOrDefault()) is not { } shot) return null;
        var then = _demo ? Demo.CreateAt(shot.At) : _snapshots.Load(shot.Id);
        if (then is null) return null;
        lock (now.Gate) return (shot, Growth.Compare(now, then, Math.Clamp(then.Allocated(DiskTree.Root) / 2000, 1, MinFile)));
    }

    private void SendGrowth(int days)
    {
        if (Shown is not { } now || _index is not { } index) return;
        if (GrowthSince(days) is not { } g) { Toast("report.noHistory"); return; }
        lock (now.Gate)
        {
            var smallest = Math.Max(1, now.Allocated(DiskTree.Root) / 5000);
            var deltas = new long[index.Buildings.Count];
            var shown = new Dictionary<int, long>();
            for (var i = 0; i < deltas.Length; i++)
            {
                var b = index.Buildings[i];
                if ((b.Flags & CityFlags.Apartment) != 0) continue;
                deltas[i] = g.Growth.Of(b.Id);
                shown[now.Parent(b.Id)] = shown.GetValueOrDefault(now.Parent(b.Id)) + deltas[i];
            }
            foreach (var d in index.Plan.Districts) if (d.Id != _root) shown[now.Parent(d.Id)] = shown.GetValueOrDefault(now.Parent(d.Id)) + g.Growth.Of(d.Id);
            // Apartman, klasörün kendi başına duran binalarla açıklanamayan farkını taşır.
            for (var i = 0; i < deltas.Length; i++)
                if (index.Buildings[i] is var b && (b.Flags & CityFlags.Apartment) != 0) deltas[i] = g.Growth.Of(b.Id) - shown.GetValueOrDefault(b.Id);
            _bridge.Send("growth", new
            {
                from = g.Shot.At.ToUnixTimeMilliseconds(), to = (_pastShot?.At ?? DateTimeOffset.Now).ToUnixTimeMilliseconds(), built = g.Growth.Built, demolished = g.Growth.Demolished,
                rows = g.Growth.Top(12, smallest).Select(r => new { id = r.Id, name = Path.GetFileName(r.Path), where = Path.GetDirectoryName(r.Path), bytes = Math.Abs(r.Delta), category = -1, files = 1, lastUsed = 0, delta = r.Delta }),
                buildings = deltas.Select((d, i) => (d, i)).Where(x => Math.Abs(x.d) >= Math.Max(1, _threshold / 4)).Select(x => new[] { x.i, x.d })
                    .Concat(index.Plan.Districts.Select((d, i) => new[] { -1 - i, g.Growth.Of(d.Id) }).Where(x => Math.Abs(x[1]) >= smallest)),
            });
        }
    }
}
