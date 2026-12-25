using System.IO;
using System.Text.Json;
using Bytropolis.Core;
using Bytropolis.Core.Model;
using Bytropolis.Core.Rules;
using Bytropolis.Layout;
using Bytropolis.Operations;
using Bytropolis.Scanning;
using Microsoft.Extensions.Logging;

namespace Bytropolis.App.City;

/// <summary>Temizlik sihirbazı (T1, T2, T5), az yer uyarısı (A1) ve haftalık özet (A2). Buradan hiçbir şey silinmez, yalnız sepete girer.</summary>
public sealed partial class CityController
{
    private const int ShownSuggestions = 300;
    private readonly SpaceWatch _space = new();
    private Timer? _spaceTimer;

    /// <summary>Pencere görünmüyorken söylenmesi gereken söz.</summary>
    public event Action<string>? Alert;

    private void WireClean()
    {
        _bridge.On("cleanup", _ => Post("cleanup", SendCleanup));
        _bridge.On("basketAddMany", p => { var ids = p.GetProperty("ids").EnumerateArray().Take(3000).Select(i => i.GetInt32()).ToList(); Post("basketAddMany", () => AddMany(ids)); });
        _bridge.On("weekly", _ => Post("weekly", () => SendWeekly(asked: true)));
        _spaceTimer = new(_ => Post("space", CheckSpace), null, TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(5));
    }

    private void SendCleanup()
    {
        if (_tree is not { } t) return;
        if (_past is not null) { Toast("basket.past"); return; }
        if (_scan is not null && _scan.Tree == t) { Toast("basket.scanning"); return; }
        var downloads = _demo ? Demo.RootPath + @"\Users\Deniz\Downloads" : _places.Profile + @"\Downloads";
        lock (t.Gate)
        {
            Zone At(int id) => _demo ? ZoneIn(t, id) : _policy.ZoneOf(t.PathOf(id)).Zone;
            var steps = new Cleanup(t, _rules, DateTime.UtcNow)
            {
                AbandonedDays = _settings.Current.AbandonedDays,
                Closed = id => (TagOf(t, id) & CityFlags.Protected) != 0, Allowed = id => At(id) != Zone.Forbidden, Personal = id => At(id) == Zone.Free,
                Downloads = id => t.PathOf(id).Equals(downloads, StringComparison.OrdinalIgnoreCase),
            }.Find().GroupBy(i => i.Kind).ToDictionary(g => g.Key, g => g.Select(i => (i.Id, i.Note)).ToList());
            // Kopyalarda kalacak dosya önerilmez; grup eskidiyse hiç gösterilmez.
            var twins = _lastCopy.Groups.Select(g => (g.Suggested, Ids: g.Files.Select(f => t.Find(f.Path)).ToList())).Where(g => g.Ids.All(i => i > 0))
                .SelectMany(g => g.Ids.Where((_, i) => i != g.Suggested)).Select(i => (Id: i, Note: (string?)null)).ToList();
            object Step(string key, List<(int Id, string? Note)>? found)
            {
                var rows = (found ?? []).OrderByDescending(f => t.Allocated(f.Id)).ToList();
                return new { key, count = rows.Count, bytes = rows.Sum(r => t.Allocated(r.Id)), rows = rows.Take(ShownSuggestions).Select(r => Row(t, r.Id, r.Note is null ? null : _t[r.Note])) };
            }
            _bridge.Send("cleanup", new
            {
                twinsDone = _twinsDone,
                steps = new[]
                {
                    Step("temporary", steps.GetValueOrDefault(CleanupKind.Temporary)), Step("rebuildable", steps.GetValueOrDefault(CleanupKind.Rebuildable)), Step("twins", twins),
                    Step("installers", steps.GetValueOrDefault(CleanupKind.Installer)), Step("empty", steps.GetValueOrDefault(CleanupKind.Empty)), Step("abandoned", steps.GetValueOrDefault(CleanupKind.Abandoned)),
                },
            });
        }
    }

    private void AddMany(IReadOnlyList<int> ids)
    {
        var before = _basket.Count;
        AddToBasket(ids);
        if (_basket.Count > before) Toast("clean.added", args: _basket.Count - before);
    }

    // ---- Az yer kaldı (A1) ----
    private void CheckSpace()
    {
        var drives = Volumes.List().Where(v => v.Type == DriveType.Fixed).Select(v => (v.Root.TrimEnd('\\'), v.Free, v.Total));
        foreach (var (drive, free) in _space.Check(drives, _settings.Current.LowSpaceGb * 1024L * 1024 * 1024))
        {
            var text = _t.Format("space.low", drive, _t.Size(free));
            _log.LogInformation("Az yer uyarısı verildi");
            if (_visible && _ready) _bridge.Send("toast", new { text, bad = true }); else Alert?.Invoke(text);
        }
    }

    // ---- Haftalık özet (A2) ----
    private void WeeklyIfDue()
    {
        if (_demo || !_settings.Current.WeeklySummary) return;
        var (now, last) = (DateTimeOffset.Now, _settings.Current.LastWeekly);
        if (last is not null && now - last < TimeSpan.FromDays(7)) return;
        if (!Shots().Any(s => now - s.At >= TimeSpan.FromDays(6.5))) return;
        if (SendWeekly(asked: false)) _settings.Update(s => s with { LastWeekly = now });
    }

    private bool SendWeekly(bool asked)
    {
        if (GrowthSince(7) is not { } g) { if (asked) Toast("report.noHistory"); return false; }
        if (!asked && g.Growth.Built + g.Growth.Demolished == 0) return false;
        var rows = g.Growth.Top(40, 1024 * 1024);
        object Line(GrowthRow r) => new { id = r.Id, name = Path.GetFileName(r.Path), where = Path.GetDirectoryName(r.Path) ?? "", bytes = Math.Abs(r.Delta), category = r.Folder ? -1 : 0, files = 0, lastUsed = 0L };
        _bridge.Send("weekly", new
        {
            from = g.Shot.At.ToUnixTimeMilliseconds(), to = DateTimeOffset.Now.ToUnixTimeMilliseconds(), built = g.Growth.Built, demolished = g.Growth.Demolished,
            grown = rows.Where(r => r.Delta > 0).Take(6).Select(Line), gone = rows.Where(r => r.Delta < 0).Take(6).Select(Line),
        });
        return true;
    }
}
