using System.IO;
using Bytropolis.Core;
using Bytropolis.Core.Model;
using Bytropolis.Operations;
using Bytropolis.Storage;

namespace Bytropolis.App.City;

/// <summary>Belediye raporu ve rozetler (E3, E4). Rozetler yalnız olanı anlatır; silmeye çağırmaz, geri alınmaz.</summary>
public sealed partial class CityController
{
    /// <summary>Sahnenin yazdırma düzenini PDF'e çevirir; pencere bağlar.</summary>
    public Func<string, Task<bool>>? PrintPdf { get; set; }
    private string? _pdf;

    private void WireReport()
    {
        _bridge.On("report", _ => Post("report", SendReport));
        _bridge.On("reportSave", p => { var excel = p.GetProperty("kind").GetString() == "xlsx"; System.Windows.Application.Current.Dispatcher.BeginInvoke(() => SaveReport(excel)); });
        _bridge.On("printReady", _ => Post("printReady", Print));
    }

    private sealed record ReportData(string Root, long Used, long Free, long Total, int Files, List<object?[]> Types, List<object?[]> Folders, List<object?[]> Largest, List<object?[]> Waste, List<object?[]> Abandoned);

    private ReportData? Collect(int most)
    {
        if (Shown is not { } t) return null;
        lock (t.Gate)
        {
            var (now, old) = (DateTime.UtcNow.Ticks, TimeSpan.TicksPerDay * _settings.Current.AbandonedDays);
            object?[] Line(int i, string? note = null) => [t.Name(i), t.Parent(i) >= 0 ? t.PathOf(t.Parent(i)) : "", t.Allocated(i), note ?? (object?)(t.LastUsed(i) > 0 ? new DateTime(t.LastUsed(i), DateTimeKind.Utc).ToLocalTime().Date : null)];
            var waste = t.Walk(_root).Where(i => t.IsDirectory(i) && t.Allocated(i) > 0 && !Above(t, i)).Select(i => (Id: i, Rule: _rules.Classify(t, i))).Where(w => w.Rule is { Kind: not Core.Rules.FolderKind.Ordinary });
            return new(t.PathOf(_root), t.Allocated(_root), _volume?.Free ?? 0, _volume?.Total ?? 0, t.FileCount(_root),
                [.. TreeQuery.ByCategory(t, _root).Select((c, i) => new object?[] { _t["type." + i], c.Files, c.Bytes }).Where(c => (int)c[1]! > 0).OrderByDescending(c => (long)c[2]!)],
                [.. TreeQuery.Largest(t, _root, most, t.IsDirectory).Select(i => Line(i))], [.. TreeQuery.Largest(t, _root, most, i => !t.IsDirectory(i)).Select(i => Line(i))],
                [.. waste.OrderByDescending(w => t.Allocated(w.Id)).Take(most).Select(w => Line(w.Id, _t[w.Rule!.TextKey]))],
                [.. TreeQuery.Largest(t, _root, most, i => !t.IsDirectory(i) && t.LastUsed(i) > 0 && now - t.LastUsed(i) >= old && ZoneIn(t, i) != Zone.Forbidden).Select(i => Line(i))]);
        }
    }

    private void SaveReport(bool excel)
    {
        var ext = excel ? "xlsx" : "pdf";
        if (Shown is null) return;
        var d = new Microsoft.Win32.SaveFileDialog { Title = _t["report.save"], Filter = excel ? "Excel|*.xlsx" : "PDF|*.pdf", FileName = $"bytropolis-{DateTime.Now:yyyy-MM-dd}.{ext}", DefaultExt = "." + ext };
        if (d.ShowDialog(Owner) == true) Post("reportWrite", () => WriteReport(excel, d.FileName));
    }

    private void WriteReport(bool excel, string path)
    {
        if (Collect(excel ? 1000 : 25) is not { } r) return;
        if (excel)
        {
            try { using var f = File.Create(path); Core.Text.Workbook.Write(f, Sheets(r)); Toast("report.saved"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Toast("error.save", bad: true); }
            return;
        }
        _pdf = path;
        static object Rows(List<object?[]> rows) => rows.Select(x => new { name = x[0], where = x[1], bytes = x[2], note = x[3] as string, at = x[3] is DateTime t ? new DateTimeOffset(t).ToUnixTimeMilliseconds() : 0 });
        _bridge.Send("print", new { root = r.Root, used = r.Used, free = r.Free, total = r.Total, files = r.Files, types = r.Types.Select(x => new { name = x[0], files = x[1], bytes = x[2] }), folders = Rows(r.Folders), largest = Rows(r.Largest), waste = Rows(r.Waste), abandoned = Rows(r.Abandoned) });
    }

    private List<Core.Text.Sheet> Sheets(ReportData r)
    {
        const double mb = 1024 * 1024;
        object?[] head = [_t["report.name"], _t["report.where"], "MB", _t["report.lastUsed"]];
        List<object?[]> In(List<object?[]> rows, string? last = null) => [last is null ? head : [head[0], head[1], head[2], last], .. rows.Select(x => new[] { x[0], x[1], (long)x[2]! / mb, x[3] })];
        return
        [
            new(_t["report.summary"], [[_t["report.title"], ""], [_t["report.root"], r.Root], [_t["report.date"], DateTime.Now.Date], [_t["report.used"] + " (MB)", r.Used / mb], [_t["report.free"] + " (MB)", r.Free / mb], [_t["report.capacity"] + " (MB)", r.Total / mb], [_t["report.files"], r.Files]], 32, 60),
            new(_t["lists.types"], [[_t["filter.type"], _t["report.files"], "MB"], .. r.Types.Select(x => new[] { x[0], x[1], (long)x[2]! / mb })], 24, 14, 16),
            new(_t["lists.folders"], In(r.Folders), 40, 70, 14, 18), new(_t["lists.files"], In(r.Largest), 40, 70, 14, 18),
            new(_t["lists.waste"], In(r.Waste, _t["report.why"]), 40, 70, 14, 60), new(_t["lists.abandoned"], In(r.Abandoned), 40, 70, 14, 18),
        ];
    }

    private async Task Print()
    {
        if (_pdf is not { } path) return;
        _pdf = null;
        var ok = false;
        try { ok = PrintPdf is { } print && await print(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException) { }
        _bridge.Send("printed", new { ok });
        Toast(ok ? "report.saved" : "error.save", bad: !ok);
    }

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
