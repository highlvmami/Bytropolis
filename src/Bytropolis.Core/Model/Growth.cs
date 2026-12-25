namespace Bytropolis.Core.Model;

/// <param name="Id">Bugünkü ağaçtaki kimlik; silinmişse -1.</param>
public sealed record GrowthRow(int Id, string Path, bool Folder, long Delta);

/// <summary>İki gün arasındaki fark (Z3).</summary>
public sealed class Growth
{
    private readonly Dictionary<int, long> _delta = [];
    private readonly List<GrowthRow> _all = [];

    private readonly HashSet<int> _fresh = [];
    private readonly DiskTree _now;

    private Growth(DiskTree now) => _now = now;

    /// <summary>Büyüyen ve yeni gelenlerin toplamı.</summary>
    public long Built { get; private set; }
    /// <summary>Küçülen ve silinenlerin toplamı.</summary>
    public long Demolished { get; private set; }

    /// <summary>Düğümün farkı. O zamanki kayıtta tek başına yer almayacak kadar küçükse 0.</summary>
    public long Of(int id)
    {
        if (_delta.TryGetValue(id, out var d)) return d;
        // Yeni gelen klasörün içindeki her şey de yenidir.
        for (var n = _now.Parent(id); n > 0; n = _now.Parent(n)) if (_fresh.Contains(n)) return _now.Allocated(id);
        return 0;
    }

    /// <param name="minFile">Geçmişte bundan küçük dosyalar tek tek bilinmez, klasör toplamında karşılaştırılır.</param>
    public static Growth Compare(DiskTree now, DiskTree then, long minFile)
    {
        var g = new Growth(now);
        g.Folder(now, DiskTree.Root, then, DiskTree.Root, minFile, now.PathOf(DiskTree.Root).TrimEnd('\\'));
        return g;
    }

    private void Folder(DiskTree now, int id, DiskTree then, int old, long minFile, string path)
    {
        _delta[id] = now.Allocated(id) - then.Allocated(old);
        var before = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        long rest = 0;
        foreach (var c in then.Children(old)) if (then.Has(c, NodeFlags.Rest)) rest -= then.Allocated(c); else before[then.Name(c)] = c;
        foreach (var c in now.Children(id))
        {
            var name = now.Name(c);
            if (before.Remove(name, out var b))
            {
                if (now.IsDirectory(c) && then.IsDirectory(b)) { Folder(now, c, then, b, minFile, path + "\\" + name); Note(c, path, name, true, _delta[c]); continue; }
                Count(now.Allocated(c) - then.Allocated(b));
                Note(c, path, name, now.IsDirectory(c), _delta[c] = now.Allocated(c) - then.Allocated(b));
                continue;
            }
            // Eskiden de vardı ama kaydedilmeyecek kadar küçüktü; toplamın içinde hesaplanır.
            if (now.Has(c, NodeFlags.Rest) || now.Allocated(c) < (now.IsDirectory(c) ? minFile / 10 : minFile)) { rest += now.Allocated(c); continue; }
            if (now.IsDirectory(c)) _fresh.Add(c);
            Count(now.Allocated(c));
            Note(c, path, name, now.IsDirectory(c), _delta[c] = now.Allocated(c));
        }
        foreach (var (name, b) in before) { Count(-then.Allocated(b)); Note(-1, path, name, then.IsDirectory(b), -then.Allocated(b)); }
        Count(rest);
    }

    private void Count(long d) { if (d > 0) Built += d; else Demolished -= d; }

    private void Note(int id, string path, string name, bool folder, long delta) { if (delta != 0) _all.Add(new(id, path + "\\" + name, folder, delta)); }

    /// <summary>
    /// Değişimi en iyi anlatan yerler. Farkın çoğu tek bir alt öğeden geliyorsa üst klasör değil o öğe gösterilir.
    /// </summary>
    public IReadOnlyList<GrowthRow> Top(int count, long smallest)
    {
        var big = _all.Where(r => Math.Abs(r.Delta) >= smallest).ToList();
        var explained = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in big)
        {
            var parent = Path.GetDirectoryName(r.Path) ?? "";
            var up = DeltaAt(parent);
            if (up != 0 && Math.Sign(up) == Math.Sign(r.Delta) && Math.Abs(r.Delta) >= Math.Abs(up) * 0.7) explained.Add(parent);
        }
        var chosen = new List<GrowthRow>();
        foreach (var r in big.Where(r => !explained.Contains(r.Path)).OrderByDescending(r => Math.Abs(r.Delta)))
        {
            // Bir klasör listedeyse içindekiler onu tekrar etmesin.
            if (chosen.Any(c => c.Folder && r.Path.StartsWith(c.Path + "\\", StringComparison.OrdinalIgnoreCase) && Math.Sign(c.Delta) == Math.Sign(r.Delta))) continue;
            chosen.Add(r);
            if (chosen.Count == count) break;
        }
        return chosen;
    }

    private Dictionary<string, long>? _paths;
    private long DeltaAt(string path) => (_paths ??= _all.ToDictionary(r => r.Path, r => r.Delta, StringComparer.OrdinalIgnoreCase)).GetValueOrDefault(path);
}

public static class Forecast
{
    public const int Never = 100_000;

    /// <summary>Diskin kaç gün sonra dolacağı (Z4). En az dört gün ve iki haftalık geçmiş yoksa null: tahmin gösterilmez.</summary>
    public static int? DaysUntilFull(IEnumerable<(DateTimeOffset At, long Used)> points, long total, DateTimeOffset now)
    {
        var days = points.Where(p => (now - p.At).TotalDays <= 100).GroupBy(p => p.At.ToLocalTime().Date).Select(g => g.MaxBy(p => p.At)).OrderBy(p => p.At).ToList();
        if (total <= 0 || days.Count < 4 || (days[^1].At - days[0].At).TotalDays < 14) return null;
        var x = days.ConvertAll(p => (p.At - now).TotalDays);
        double mx = x.Average(), my = days.Average(p => (double)p.Used), over = 0, under = 0;
        for (var i = 0; i < x.Count; i++) { over += (x[i] - mx) * (days[i].Used - my); under += (x[i] - mx) * (x[i] - mx); }
        var perDay = over / under;
        if (perDay <= 0) return Never;
        return (int)Math.Min(Never, Math.Max(0, total - days[^1].Used) / perDay);
    }
}
