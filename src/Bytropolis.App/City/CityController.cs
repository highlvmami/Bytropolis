using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using System.Threading.Channels;
using System.Windows;
using Bytropolis.App.Bridge;
using Bytropolis.Core;
using Bytropolis.Core.Model;
using Bytropolis.Core.Rules;
using Bytropolis.Layout;
using Bytropolis.Operations;
using Bytropolis.Scanning;
using Bytropolis.Storage;
using Microsoft.Extensions.Logging;

namespace Bytropolis.App.City;

/// <summary>
/// Şehrin durumu. Sahneden gelen her istek tek sıralı kuyrukta işlenir; arayüz iş parçacığı hiç beklemez
/// ve şehir durumu için ayrıca kilit gerekmez.
/// </summary>
public sealed partial class CityController
{
    private readonly WebBridge _bridge;
    private readonly SettingsStore _settings;
    private readonly Appearance _appearance;
    private readonly TreeCache _cache;
    private readonly KnownLocations _places;
    private readonly FolderRules _rules;
    private readonly AppOwner _owner;
    private readonly StartOptions _start;
    private readonly ILogger<CityController> _log;
    private readonly Texts _t = Texts.Current;
    private readonly Channel<(string Name, Func<Task> Work)> _queue = Channel.CreateUnbounded<(string, Func<Task>)>(new() { SingleReader = true });
    private readonly ConcurrentDictionary<int, CityFlags> _tags = [];
    private readonly PlanMemory _memory = new();

    private ProtectionPolicy _policy;
    private DiskTree? _tree;
    private PlanIndex? _index;
    private ScanSession? _scan;
    private VolumeInfo? _volume;
    private int _root, _denied;
    private long _threshold = 1;
    private DateTimeOffset? _scannedAt;
    private bool _stale, _demo, _wired, _visible = true, _ready, _rested;

    public CityController(WebBridge bridge, SettingsStore settings, Appearance appearance, TreeCache cache, KnownLocations places, FolderRules rules,
        AppOwner owner, StartOptions start, ChangeLog history, HashCache hashes, SnapshotStore snapshots, ILogger<CityController> log)
    {
        (_bridge, _settings, _appearance, _cache, _places, _rules, _owner, _start, _log) = (bridge, settings, appearance, cache, places, rules, owner, start, log);
        _policy = NewPolicy();
        (_history, _warnings, _changer) = (history, new(rules, Warnings.CloudRoots()), new(() => _policy, _lastCopy));
        _hashes = new(hashes);
        _snapshots = snapshots;
        settings.Changed += _ => { _policy = NewPolicy(); _tags.Clear(); SendSettings(); Post("live-setting", LiveSettingChanged); };
        appearance.Changed += SendSettings;
        // Pencere ve WebView2 açılırken son şehir okunup planlanır, sahne hazır olunca yalnız gönderilir.
        if (!start.Demo && start.Path is null && settings.Current.LastTarget is { } last && cache.ScannedAt(last) is not null)
            Post("preload", () => { if (Directory.Exists(last)) ShowCached(last); });
        _ = Task.Run(PumpAsync);
    }

    /// <summary>Sahne hazır olmadan çizilen şehir burada bekler.</summary>
    /// <summary>Tarama bitti, şehir yerleşti: geçici bellek bırakılabilir.</summary>
    public event Action? Settled;
    private Action? _held;
    private Action? _afterPaint;

    /// <summary>İşi şehir ekranda görününce başlatır; sahne haber vermezse en geç üç saniye sonra.</summary>
    private void AfterPaint(Action work)
    {
        _afterPaint = work;
        _ = Task.Delay(3000).ContinueWith(_ => Post("after-paint", RunAfterPaint), TaskScheduler.Default);
    }

    private void RunAfterPaint() { var w = _afterPaint; _afterPaint = null; w?.Invoke(); }

    public Window? Owner { get; set; }

    private ProtectionPolicy NewPolicy() => new(_places, _rules, _settings.Current.UserProtected);

    // ---- Kuyruk ----
    private void Post(string name, Func<Task> work) => _queue.Writer.TryWrite((name, work));
    private void Post(string name, Action work) => Post(name, () => { work(); return Task.CompletedTask; });

    private async Task PumpAsync()
    {
        await foreach (var (name, work) in _queue.Reader.ReadAllAsync())
        {
            try { await work(); }
            catch (Exception e)
            {
                _log.LogError(e, "İstek tamamlanamadı: {Name}", name);
                Toast("error.request", bad: true);
            }
        }
    }

    private void Toast(string key, bool bad = false, params object[] args) => _bridge.Send("toast", new { text = _t.Format(key, args), bad });

    // ---- Bağlantı ----
    public void Wire()
    {
        if (_wired) return;
        _wired = true;
        static int Id(JsonElement p) => p.GetProperty("id").GetInt32();
        _bridge.On("ready", _ => Post("ready", Hello));
        _bridge.On("painted", _ => { _log.LogInformation("Şehir göründü: açılıştan {Ms:0} ms sonra", SinceStart); Healthy(); Post("painted", RunAfterPaint); });
        _bridge.On("sceneError", p => _log.LogError("Sahne hatası: {Message}", p.GetProperty("message").GetString()));
        _bridge.On("drives", _ => Post("drives", SendDrives));
        _bridge.On("home", _ => Post("home", () => { StopCity(); _bridge.Send("start", new { }); }));
        _bridge.On("scan", p => { var key = p.GetProperty("key").GetString(); Post("scan", () => ScanDrive(key)); });
        _bridge.On("pickFolder", _ => PickFolder());
        _bridge.OnFiles("dropFolder", paths => { if (paths.FirstOrDefault() is { } f) OpenPath(Directory.Exists(f) ? f : Path.GetDirectoryName(f) ?? f); });
        _bridge.On("demo", _ => OpenDemo());
        _bridge.On("pause", _ => { _scan?.Pause(); SendProgress(); });
        _bridge.On("resume", _ => { _scan?.Resume(); SendProgress(); });
        _bridge.On("cancel", _ => _scan?.Cancel());
        _bridge.On("focus", p => { var id = Id(p); Post("focus", () => Focus(id)); });
        _bridge.On("up", _ => Post("up", () => { if (_tree is { } t && _root != DiskTree.Root) Focus(t.Parent(_root)); }));
        _bridge.On("card", p => { var (id, a) = (Id(p), p.GetProperty("apartment").GetBoolean()); Post("card", () => SendCard(id, a)); });
        _bridge.On("locate", p => { var id = Id(p); Post("locate", () => Locate(id)); });
        _bridge.On("openApartment", p => { var b = p.GetProperty("building").GetInt32(); Post("openApartment", () => OpenApartment(b)); });
        _bridge.On("lists", _ => Post("lists", SendLists));
        _bridge.On("search", p => { var f = ReadFilter(p); Interlocked.Increment(ref _searchTurn); var turn = _searchTurn; Post("search", () => { if (turn == _searchTurn) Search(f); }); });
        _bridge.On("reveal", p => { var id = Id(p); Post("reveal", () => Reveal(id)); });
        _bridge.On("properties", p => { var id = Id(p); Post("properties", () => Properties(id)); });
        _bridge.On("copyPath", p => { var id = Id(p); Post("copyPath", () => CopyPath(id)); });
        _bridge.On("bookmark", p => { var id = Id(p); Post("bookmark", () => ToggleBookmark(id)); });
        _bridge.On("goBookmark", p => { var i = p.GetProperty("index").GetInt32(); Post("goBookmark", () => GoBookmark(i)); });
        _bridge.On("setting", p => ChangeSetting(p.GetProperty("key").GetString(), p.GetProperty("value")));
        _bridge.On("openSettings", _ => OpenWindow(() => new Windows.SettingsWindow(_settings, this)));
        _bridge.On("saveImage", p => SaveImage(p.GetProperty("data").GetBytesFromBase64()));
        WireChanges();
        WireSimilar();
        WirePrograms();
    }

    private void OpenWindow(Func<Window> create) => System.Windows.Application.Current.Dispatcher.BeginInvoke(() => create().ShowDialog());

    private static double SinceStart => (DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMilliseconds;

    /// <summary>Sahne kapatılsa bir şey yarım kalmaz mı? Tarama, arama ve geçmişe bakış bitmeden kapatılmaz.</summary>
    public bool CanRest => _ready && _scan is null && _past is null && _afterPaint is null && _twinStop is null && _similarStop is null;

    /// <summary>Pencere uzun süre görünmeyince sahne kapanır, ağaç ve canlı izleme kalır. Pencere açılınca <see cref="Hello"/> aynı şehri yeniden yollar.</summary>
    public void Rest() => (_ready, _rested) = (false, true);

    private void Hello()
    {
        _ready = true;
        _log.LogInformation("Sahne hazır: {Ms:0} ms", SinceStart);
        SendTexts();
        SendSettings();
        SendDrives();
        SendBasket();
        if (_rested)
        {
            (_rested, _held) = (false, null);
            _bridge.Send("visible", new { on = _visible });
            if (Shown is null) _bridge.Send("start", new { }); else { SendCity(keep: false); SendSimilar(); }
            return;
        }
        if (_start.Demo) { Healthy(); OpenDemo(); return; }
        if (_start.Path is { } p) { Healthy(); OpenPath(p); return; }
        // Son bakılan şehir önbellekten hemen açılır, arkada yenilenir.
        if (_held is { } city && _tree is { } t)
        {
            _held = null;
            city();
            _log.LogInformation("Önbellekteki şehir gönderildi: {Ms:0} ms", SinceStart);
            AfterPaint(() => StartScan(t.PathOf(DiskTree.Root)));
            return;
        }
        _held = null;
        Healthy();
        if (_settings.Current.LastTarget is { } last && _cache.ScannedAt(last) is not null && Directory.Exists(last)) Open(last);
        else _bridge.Send("start", new { });
    }

    public void SendTexts() => _bridge.Send("hello", new { texts = _t.All, lang = _t.Language, version = AppInfo.Version, demo = _demo, dark = _appearance.Dark });

    private void SendSettings()
    {
        if (!_ready) return;
        var s = _settings.Current;
        _bridge.Send("settings", new
        {
            s.CityTheme, s.Quality, s.ColorMode, s.ColorBlind, showLogical = s.ShowLogicalSize, reduceMotion = _appearance.ReduceMotion, s.DayNight, s.Weather, s.Traffic, s.Scenery, s.Sound,
            battery = Appearance.OnBattery, dark = _appearance.Dark, live = _live, s.AbandonedDays, s.TourDone,
            bookmarks = s.Bookmarks.Select((b, i) => new { index = i, name = b.Name }),
        });
    }

    /// <summary>Sahne yalnız bu görünüm ayarlarını değiştirebilir. Koruma ve güncelleme ayarları WPF penceresindedir.</summary>
    private void ChangeSetting(string? key, JsonElement value)
    {
        _settings.Update(s => key switch
        {
            "colorMode" when value.GetString() is "type" or "age" or "size" or "removable" => s with { ColorMode = value.GetString()! },
            "tourDone" => s with { TourDone = value.GetBoolean() },
            _ => s,
        });
    }

    public void SettingsChanged(bool replan)
    {
        SendTexts();
        SendSettings();
        if (replan) Post("replan", () => { if (_tree is not null) SendCity(keep: true); });
    }

    // ---- Açma ve tarama ----
    private void SendDrives() => _bridge.Send("drives", new
    {
        items = Volumes.List().Select(v => new
        {
            key = v.Root, name = $"{(v.Label.Length > 0 ? v.Label : _t["drive.unnamed"])} ({v.Root.TrimEnd('\\')})", fs = v.FileSystem, kind = KindOf(v.Type), total = v.Total, free = v.Free,
            cached = _cache.ScannedAt(v.Root)?.ToUnixTimeMilliseconds(),
        }),
    });

    private static string KindOf(DriveType t) => t is DriveType.Fixed or DriveType.Removable or DriveType.Network or DriveType.CDRom or DriveType.Ram ? t.ToString() : "Unknown";

    private void ScanDrive(string? key)
    {
        if (Volumes.List().FirstOrDefault(v => v.Root == key) is { } v) Open(v.Root);
    }

    private void PickFolder() => System.Windows.Application.Current.Dispatcher.BeginInvoke(() =>
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = _t["start.folder"] };
        if (d.ShowDialog(Owner) == true) OpenPath(d.FolderName);
    });

    public void OpenPath(string path) => Post("open", () =>
    {
        // "C:" Windows için sürücü kökü değil, o sürücüdeki geçerli klasördür.
        if (path.EndsWith(':')) path += "\\";
        if (!Directory.Exists(path)) { Toast("scan.missing", bad: true); return; }
        Open(path);
    });

    public void OpenDemo() => Post("demo", () =>
    {
        StopCity();
        (_demo, _tree, _volume, _scannedAt, _stale, _denied, _root) = (true, _start.Large > 0 ? Demo.CreateLarge(_start.Large) : Demo.Create(), null, null, false, 0, DiskTree.Root);
        SendCity(keep: false);
    });

    private void Open(string path)
    {
        StopCity();
        _demo = false;
        path = Path.GetFullPath(path);
        _settings.Update(s => s with { LastTarget = path });
        if (path.StartsWith(@"\\", StringComparison.Ordinal)) Toast("scan.network");
        ShowCached(path);
        StartScan(path);
    }

    private void ShowCached(string path)
    {
        if (_cache.ScannedAt(path) is not { } at || _cache.Load(path) is not { } cached) return;
        (_tree, _volume, _scannedAt, _stale, _root) = (cached, Volumes.For(path), at, true, DiskTree.Root);
        _denied = CountDenied(cached);
        SendCity(keep: false);
    }

    public void Rescan() => Post("rescan", () => { if (!_demo && _tree is { } t) StartScan(t.PathOf(DiskTree.Root)); });

    private void StartScan(string path)
    {
        _scan?.Cancel();
        var scan = new ScanSession(new() { Path = path, Excluded = _settings.Current.Excluded });
        Watch(scan);
        _scan = scan;
        // Önbellekten gelen şehir varsa yeni tarama bitene kadar o gösterilir.
        var fresh = _tree is null;
        if (fresh) (_tree, _volume, _scannedAt, _stale, _root) = (scan.Tree, scan.Volume, null, false, DiskTree.Root);
        _log.LogInformation("Başladı: {Scan}", scan.ToString());
        _ = Task.Run(async () =>
        {
            var run = scan.RunAsync();
            var nextCity = TimeSpan.FromMilliseconds(500);
            while (await Task.WhenAny(run, Task.Delay(200)) != run)
            {
                if (_scan != scan) continue;
                SendProgress();
                if (!fresh || scan.Progress.State != ScanState.Running || scan.Progress.Elapsed < nextCity) continue;
                var cost = System.Diagnostics.Stopwatch.StartNew();
                var drawn = new TaskCompletionSource();
                Post("scan-city", () => { if (_scan == scan) SendCity(keep: true); drawn.SetResult(); });
                await drawn.Task;
                // Şehir büyüdükçe yeniden çizim seyrekleşir, tarama yavaşlamaz.
                nextCity = scan.Progress.Elapsed + TimeSpan.FromMilliseconds(Math.Max(1200, cost.ElapsedMilliseconds * 12));
            }
            ScanState state;
            try { state = await run; }
            catch (IOException e) { _log.LogError(e, "Tarama durdu"); state = ScanState.Failed; }
            Post("scan-end", () => Finish(scan, state, fresh));
        });
    }

    private void Finish(ScanSession scan, ScanState state, bool fresh)
    {
        if (_scan != scan) return;
        SendProgress();
        _scan = null;
        var p = scan.Progress;
        _log.LogInformation("Tarama {State}: {Files} dosya, {Folders} klasör, {Denied} erişilemedi, {Ms:0} ms", state, p.Files, p.Folders, p.Denied, p.Elapsed.TotalMilliseconds);
        if (state != ScanState.Completed) { if (fresh) SendCity(keep: true); return; }

        LeavePast();
        var focus = fresh || _tree is null ? null : _tree.PathOf(_root);
        ResetBasketFor(scan.Tree);
        (_tree, _volume, _scannedAt, _stale, _denied) = (scan.Tree, scan.Volume is null ? null : Volumes.For(scan.Tree.PathOf(0)), DateTimeOffset.Now, false, p.Denied);
        _tags.Clear();
        if (fresh) _memory.Clear();
        lock (_tree.Gate) _root = focus is null ? _root : Math.Max(0, _tree.Find(focus));
        SendCity(keep: true);
        lock (_tree.Gate) _cache.Save(_tree);
        ScanCompleted();
        lock (_tree.Gate) _tree.Compact();
        Settled?.Invoke();
    }

    private static int CountDenied(DiskTree t) => t.Walk(0).Count(i => t.Has(i, NodeFlags.AccessDenied));

    private void SendProgress()
    {
        if (_scan is not { } s) return;
        var p = s.Progress;
        _bridge.Send("scan", new
        {
            state = p.State.ToString().ToLowerInvariant(), files = p.Files, folders = p.Folders, bytes = p.Allocated, denied = p.Denied, current = p.CurrentFolder,
            elapsed = (long)p.Elapsed.TotalMilliseconds, estimate = p.Estimate,
        });
    }

    private void StopCity()
    {
        _scan?.Cancel();
        _scan = null;
        _afterPaint = null;
        StopWatching();
        StopTwins(); StopSimilar();
        LeavePast();
        ClearBasket();
        (_tree, _index) = (null, null);
        _tags.Clear();
        _memory.Clear();
    }

    public void Stop()
    {
        var live = _live;
        _scan?.Cancel();
        StopWatching();
        StopTwins(); StopSimilar();
        // Canlı değişiklikler kaybolmasın: kapanırken önbellek tazelenir.
        if (live && _scan is null && _tree is { } t && !_demo) { try { lock (t.Gate) _cache.Save(t); } catch (IOException e) { _log.LogWarning(e, "Önbellek yazılamadı"); } }
        _queue.Writer.TryComplete();
    }

    public void SetVisible(bool on)
    {
        if (_visible == on) return;
        _visible = on;
        _bridge.Send("visible", new { on });
        if (on) Post("visible", async () => { await FlushLive(); if (_undrawn > 0 && _tree is not null && _scan is null) Draw(); });
    }

    // ---- Çizim ----
    private PlanOptions Options(DiskTree tree) => new()
    {
        Root = _root, UseLogicalSize = _settings.Current.ShowLogicalSize, AbandonedDays = _settings.Current.AbandonedDays, Tag = id => TagOf(tree, id), NowUtc = _pastShot?.At.UtcDateTime ?? DateTime.UtcNow,
        MaxBuildings = _settings.Current.Quality switch { "low" => 12_000, "high" => 60_000, _ => 32_000 },
    };

    private CityFlags TagOf(DiskTree tree, int id) => tree != Shown ? Compute(tree, id) : _tags.GetOrAdd(id, i => Compute(tree, i));

    private CityFlags Compute(DiskTree tree, int id)
    {
        if (id == DiskTree.Root && tree.RootPath.EndsWith(':')) return CityFlags.None;
        var path = tree.PathOf(id);
        var flags = _rules.Classify(tree, id).Kind switch { FolderKind.Regenerable => CityFlags.Waste, FolderKind.Temporary => CityFlags.Temporary, _ => CityFlags.None };
        if (_demo) return flags | (path is @"X:\Windows" or @"X:\Program Files" ? CityFlags.Protected : path == @"X:\Users\Deniz\AppData" ? CityFlags.Caution : 0);
        var zone = _policy.ZoneOf(path);
        // Kullanıcı kökü gibi yalnız kendisi korunan yerler duvarla çevrilmez, içleri serbesttir.
        if (zone.Zone == Zone.Forbidden && zone.Reason is not ("zone.root" or "zone.profile") && !_policy.OnlyContainsProtected(path)) flags |= CityFlags.Protected;
        else if (zone.Zone == Zone.Caution) flags |= CityFlags.Caution;
        return flags;
    }

    /// <summary>Ekrandaki ağaç: bugünkü ya da zaman makinesindeki.</summary>
    private DiskTree? Shown => _past ?? _tree;

    private void SendCity(bool keep)
    {
        if (Shown is not { } tree) return;
        byte[] packet;
        object meta;
        lock (tree.Gate)
        {
            if (!tree.IsValid(_root)) _root = DiskTree.Root;
            var options = Options(tree);
            _threshold = CityPlanner.FindThreshold(tree, options);
            var plan = CityPlanner.Plan(tree, options, _memory);
            _index = new PlanIndex(plan);
            packet = CityPacket.Write(plan);
            var path = new List<object>();
            for (var n = _root; n >= 0; n = tree.Parent(n)) path.Insert(0, new { id = n, name = n == 0 ? tree.PathOf(0) : tree.Name(n) });
            var scanning = _scan is not null && _scan.Tree == tree;
            var whole = _volume is not null && tree.RootPath.Equals(_volume.Root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            meta = new
            {
                path, bytes = tree.Allocated(_root), logical = tree.Logical(_root), files = tree.FileCount(_root), denied = _denied,
                unaccounted = whole && !scanning && _past is null ? _volume!.Used - tree.Allocated(0) : (long?)null,
                scannedAt = _scannedAt?.ToUnixTimeMilliseconds(), stale = _stale, scanning, live = _live, keep, used = _pastShot?.Used ?? _volume?.Used ?? 0, total = _pastShot?.Total ?? _volume?.Total ?? 0,
                past = _pastShot?.At.ToUnixTimeMilliseconds(), canGoUp = _root != DiskTree.Root,
            };
        }
        if (_ready && _twinsDone) Post("twins", SendTwins);
        if (_ready) { _bridge.SendBuffer("city", meta, packet); Settled?.Invoke(); }
        else _held = () => _bridge.SendBuffer("city", meta, packet);
    }

    private void Focus(int id)
    {
        if (Shown is not { } tree) return;
        lock (tree.Gate)
        {
            if (!tree.IsValid(id)) return;
            _root = tree.IsDirectory(id) ? id : tree.Parent(id);
        }
        SendCity(keep: false);
    }

    private void OpenApartment(int building)
    {
        if (Shown is not { } tree || _index is not { } index || building < 0 || building >= index.Buildings.Count) return;
        var home = index.Buildings[building];
        if ((home.Flags & CityFlags.Apartment) == 0) return;
        byte[] packet;
        lock (tree.Gate)
        {
            var inside = CityPlanner.PlanApartment(tree, Options(tree) with { Root = home.Id }, home.Rect, _threshold);
            if (inside.Buildings.Count == 0) return;
            index.Add(inside.Buildings);
            packet = CityPacket.Write(inside);
        }
        _bridge.SendBuffer("detail", new { home = building }, packet);
    }

    private void Locate(int id)
    {
        if (Shown is not { } tree) return;
        int building;
        lock (tree.Gate)
        {
            if (!tree.IsValid(id)) { Toast("card.gone"); return; }
            building = _index?.Find(tree, id) ?? -1;
            var district = tree.IsDirectory(id) && _index!.Plan.Districts.Any(d => d.Id == id);
            if (district) { _root = id; building = -2; }
            else if (building < 0 || !_index!.IsOwn(building, id)) { _root = tree.Parent(id); building = -3; }
        }
        if (building <= -2) SendCity(keep: false);
        if (building == -2) return;
        if (building == -3)
        {
            lock (tree.Gate) building = _index!.Find(tree, id);
            if (building >= 0 && !_index.IsOwn(building, id)) { OpenApartment(building); lock (tree.Gate) building = _index.Find(tree, id); }
        }
        if (building >= 0) _bridge.Send("located", new { building, id });
    }
}
