using System.IO;
using Bytropolis.Core;
using Bytropolis.Core.Model;
using Bytropolis.Operations;
using Bytropolis.Storage;

namespace Bytropolis.App.City;

/// <summary>Belediye raporu ve rozetler (E3, E4). Rozetler yalnız olanı anlatır; silmeye çağırmaz, geri alınmaz.</summary>
public sealed partial class CityController
{
    private void WireReport() => _bridge.On("report", _ => Post("report", SendReport));

    private void SendReport()
    {
        var month = GrowthSince(30);
        var fastest = month?.Growth.Top(40, 1).FirstOrDefault(r => r.Folder && r.Delta > 0);
        var s = _settings.Current;
        _bridge.Send("report", new
        {
            built = month?.Growth.Built ?? 0, demolished = month?.Growth.Demolished ?? 0, fastest = fastest is null ? null : Path.GetFileName(fastest.Path), fastestBytes = fastest?.Delta ?? 0,
            badges = Badges.All.Select(b => new { key = b, earned = s.Badges.Contains(b) }), cleaned = s.CleanedBytes,
        });
    }

    /// <summary>Geri Dönüşüm Kutusu'na giden öğelerden sonra.</summary>
    private void Cleaned(IReadOnlyList<ItemResult> done)
    {
        if (done.Count == 0) return;
        var twin = _lastCopy.Groups.Any(g => g.Files.Any(f => done.Any(d => d.Target.Path.Equals(f.Path, StringComparison.OrdinalIgnoreCase))));
        _settings.Update(s => s with { CleanedBytes = s.CleanedBytes + done.Sum(d => d.Target.Bytes) });
        Award(Badges.For(_settings.Current.CleanedBytes, cleanedAny: true, twin, TimeSpan.Zero));
    }

    /// <summary>Geri alınan temizlik toplamdan düşülür, kazanılmış rozet kalır.</summary>
    private void Uncleaned(long bytes) => _settings.Update(s => s with { CleanedBytes = Math.Max(0, s.CleanedBytes - bytes) });

    private void AwardForHistory()
    {
        if (_demo || _tree is not { } t) return;
        var shots = _snapshots.List(t.RootPath);
        if (shots.Count > 1) Award(Badges.For(0, false, false, shots[^1].At - shots[0].At));
    }

    private void Award(IEnumerable<string> badges)
    {
        foreach (var b in badges.Except(_settings.Current.Badges).ToList())
        {
            _settings.Update(s => s with { Badges = [.. s.Badges, b] });
            Toast("badge.new", args: _t["badge." + b]);
        }
    }
}
