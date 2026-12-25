using System.Diagnostics;
using System.IO;
using Bytropolis.Core;
using Bytropolis.Core.Model;
using Bytropolis.Scanning;
using Microsoft.Extensions.Logging;

namespace Bytropolis.App.City;

/// <summary>Canlı izleme (C1–C7). Ağaç her zaman güncellenir; şehir yalnız göze görünen bir şey değişince yeniden çizilir.</summary>
public sealed partial class CityController
{
    /// <summary>Bundan çok değişiklik tek tek canlandırılmaz, özetlenir (C5).</summary>
    private const int MostAnimated = 12;

    private LiveWatcher? _watcher;
    private Func<string, string, bool>? _excluded;
    private bool _live, _flushing;
    private long _undrawn, _lastDraw, _lastNews, _drawCost, _lastRescan;
    private int _quietEvents;
    private double _rush;
    private long _lastRush;

    /// <summary>Tarama başlarken açılır: tarama sürerken olanlar birikir, bitince uygulanır.</summary>
    private void Watch(ScanSession scan)
    {
        StopWatching();
        _excluded = (folder, name) => scan.IsExcluded(folder.TrimEnd('\\') + "\\", name);
        if (!_settings.Current.LiveWatch) return;
        var own = AppPaths.Data.TrimEnd('\\') + "\\";
        try
        {
            // Kendi ayar ve tarayıcı dosyalarımızın hareketi kullanıcının işi değildir.
            var w = new LiveWatcher(scan.Tree.RootPath, p => p.StartsWith(own, StringComparison.OrdinalIgnoreCase));
            w.Ready += () => Post("live", FlushLive);
            w.Lost += () => Post("live-lost", () => { if (_watcher == w) { StopWatching(); Toast("live.lost", bad: true); if (_tree is not null) SendCity(keep: true); } });
            (_watcher, _live) = (w, true);
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            _log.LogWarning(e, "Canlı izleme açılamadı");
            Toast("live.unavailable");
        }
    }

    private void StopWatching()
    {
        _watcher?.Dispose();
        (_watcher, _live) = (null, false);
    }

    /// <summary>Ayardan açılıp kapatılınca.</summary>
    private void LiveSettingChanged()
    {
        if (_demo || _tree is not { } t || _settings.Current.LiveWatch == _live) return;
        if (!_settings.Current.LiveWatch) { StopWatching(); SendCity(keep: true); return; }
        // Kapalıyken ne değiştiği bilinmez; izleme yeni bir taramayla başlar.
        StartScan(t.PathOf(DiskTree.Root));
    }

    private async Task FlushLive()
    {
        if (_watcher is not { } w || _tree is not { } tree || _scan is not null || _flushing) return;
        _flushing = true;
        try
        {
            var batch = w.Take();
            if (batch.Overflow) { Missed(tree); return; }
            if (batch.Paths.Count > 0) await ApplyLive(tree, batch);
            else if (_visible && _undrawn > 0) Draw();
        }
        finally { _flushing = false; }
    }

    /// <summary>Windows olay kaçırdıysa hangi klasör olduğunu söylemez; güvenli olan ağacın tamamına yeniden bakmaktır (C6).</summary>
    private void Missed(DiskTree tree)
    {
        var path = tree.PathOf(DiskTree.Root);
        Toast("live.rescan", args: path);
        _log.LogWarning("İzleme tamponu taştı, yeniden taranıyor");
        // Aralıksız taşmada bilgisayarı taramayla meşgul etmeyelim.
        var wait = TimeSpan.FromSeconds(60) - Stopwatch.GetElapsedTime(_lastRescan);
        _lastRescan = Stopwatch.GetTimestamp();
        if (_lastRescan == 0 || wait <= TimeSpan.Zero) { StartScan(path); return; }
        _ = Task.Delay(wait).ContinueWith(_ => Post("rescan", () => { if (_tree == tree && _scan is null) StartScan(path); }), TaskScheduler.Default);
    }

    private async Task ApplyLive(DiskTree tree, LiveBatch batch)
    {
        var dying = new List<object>();
        var shown = Shown == tree;
        var changes = TreePatch.Apply(tree, batch.Paths, _excluded, id =>
        {
            _basket.Remove(id);
            if (shown && _index is { } index && dying.Count <= MostAnimated && index.Find(tree, id) is >= 0 and var b && index.IsOwn(b, id)) dying.Add(new { kind = "delete", building = b, name = tree.Name(id) });
        });
        if (changes.Count == 0) return;
        foreach (var c in changes) if (tree.IsValid(c.Id) && tree.IsDirectory(c.Id)) { _tags.Clear(); break; }

        // Görünen bir bina doğdu, öldü ya da belirgin büyüdüyse şehir yeniden çizilir; günlük dosyalarının kıpırtısı birikir.
        bool matters;
        List<(string Kind, int Id)> seen;
        lock (tree.Gate)
        {
            seen = [.. changes.Where(c => c.Kind != ChangeKindOnDisk.Delete && tree.IsValid(c.Id) && tree.IsUnder(c.Id, _root) && tree.Allocated(c.Id) >= _threshold)
                .Where(c => c.Kind != ChangeKindOnDisk.Grow || Math.Abs(c.Delta) * 20 >= tree.Allocated(c.Id)).Select(c => (c.Kind.ToString().ToLowerInvariant(), c.Id)).DistinctBy(c => c.Id)];
            _undrawn += changes.Sum(c => Math.Abs(c.Delta)) + changes.Count;
            matters = seen.Count > 0 || dying.Count > 0 || _undrawn * 200 > tree.Allocated(_root);
        }
        if (_basket.Count > 0) SendBasket();
        // Uygulama günlerce açık kalırsa her güne bir kayıt düşer.
        if (DateTimeOffset.Now.Date != _lastShot.Date) TakeSnapshot();
        if (!shown || !_visible) return;
        Arrivals(tree, changes);

        // Uzun süren bir derleme her seferinde az değişiklik getirir; son on saniyenin yoğunluğuna bakılır.
        _rush = _rush * Math.Exp(-Stopwatch.GetElapsedTime(_lastRush).TotalSeconds / 10) + changes.Count;
        _lastRush = Stopwatch.GetTimestamp();
        var many = seen.Count + dying.Count > MostAnimated || _rush > 150;
        _quietEvents += many ? changes.Count : 0;
        var due = Stopwatch.GetElapsedTime(_lastDraw) > TimeSpan.FromMilliseconds(Math.Max(1000, _drawCost * 10));
        if (!matters && Stopwatch.GetElapsedTime(_lastDraw) < TimeSpan.FromSeconds(30) || !due) { Later(); return; }

        if (!many && dying.Count > 0)
        {
            _bridge.Send("live", new { events = dying, summary = (object?)null, replan = false, quiet = !News() });
            if (!_appearance.ReduceMotion) await Task.Delay(900);
        }
        var old = _index;
        Draw();
        if (many)
        {
            if (!News()) return;
            _bridge.Send("live", new { events = Array.Empty<object>(), summary = Busiest(tree, changes) is { } name ? new { name, count = _quietEvents } : null, replan = false });
            _quietEvents = 0;
            return;
        }
        List<object> events;
        lock (tree.Gate) events = [.. seen.Select(s => (s.Kind, s.Id, B: _index!.Find(tree, s.Id))).Where(s => s.B >= 0 && _index!.IsOwn(s.B, s.Id)).Select(s => (object)new { kind = s.Kind, building = s.B, name = tree.Name(s.Id), from = s.Kind == "move" ? Before(old, s.Id) : null })];
        if (events.Count > 0) _bridge.Send("live", new { events, summary = (object?)null, replan = false, quiet = dying.Count > 0 || !News() });
    }

    /// <summary>Taşınan binanın önceki yeri; sahnede kendi başına durmuyorduysa null.</summary>
    private static object? Before(Layout.PlanIndex? old, int id)
    {
        for (var i = 0; old is not null && i < old.Buildings.Count; i++)
            if (old.IsOwn(i, id)) { var b = old.Buildings[i]; return new { x = b.Rect.X, z = b.Rect.Z, w = b.Rect.W, d = b.Rect.D, h = b.Height }; }
        return null;
    }

    /// <summary>İndirilenler'e yeni dosya gelince limana gemi, havaalanına uçak (G3). Tarayıcı inerken geçici ad kullanır, bitince adını değiştirir.</summary>
    private void Arrivals(DiskTree tree, List<TreeChange> changes)
    {
        lock (tree.Gate)
            if (Arrival.Of(tree, changes, _places.Profile + @"\Downloads") is { } size) _bridge.Send("arrived", new { ship = size >= Arrival.Ship });
    }

    /// <summary>Haber balonu en çok üç saniyede bir çıkar.</summary>
    private bool News()
    {
        if (_lastNews != 0 && Stopwatch.GetElapsedTime(_lastNews) < TimeSpan.FromSeconds(3)) return false;
        _lastNews = Stopwatch.GetTimestamp();
        return true;
    }

    private void Draw()
    {
        var start = Stopwatch.GetTimestamp();
        if (_volume is { } v && Volumes.For(v.Root) is { } now) _volume = now;
        SendCity(keep: true);
        _lastDraw = Stopwatch.GetTimestamp();
        _drawCost = (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        _undrawn = 0;
        if (_watcher is { } w) w.Pace = TimeSpan.FromMilliseconds(Math.Clamp(_drawCost * 4, 700, 5000));
    }

    private bool _later;

    /// <summary>Sonraki olay gelmezse de bekleyen değişiklik ekrana düşer.</summary>
    private void Later()
    {
        if (_later) return;
        _later = true;
        var wait = Math.Clamp(_drawCost * 10, 1000, 30_000);
        _ = Task.Delay((int)wait).ContinueWith(_ => Post("live-draw", () =>
        {
            _later = false;
            if (_visible && Shown == _tree && _tree is { } t && _scan is null && _undrawn * 1000 > t.Allocated(_root)) Draw();
        }), TaskScheduler.Default);
    }

    private string? Busiest(DiskTree tree, List<TreeChange> changes)
    {
        lock (tree.Gate)
        {
            var count = new Dictionary<int, int>();
            foreach (var c in changes)
            {
                // Çıkarılan kaydın üstü hâlâ bilinir.
                var n = c.Id;
                while (n > 0 && tree.Parent(n) != _root) n = tree.Parent(n);
                if (n <= 0) continue;
                var at = tree.IsValid(n) && tree.IsDirectory(n) ? n : _root;
                count[at] = count.GetValueOrDefault(at) + 1;
            }
            if (count.Count == 0) return null;
            var top = count.MaxBy(c => c.Value).Key;
            return top == DiskTree.Root ? tree.PathOf(top) : tree.Name(top);
        }
    }
}
