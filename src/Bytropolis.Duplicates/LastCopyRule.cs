using Bytropolis.Operations;
using Bytropolis.Scanning;

namespace Bytropolis.Duplicates;

/// <summary>
/// Bir grubun bütün kopyaları silinemez (K6). Arayüz ne derse desin, silme çekirdeği her öğede buna sorar.
/// Silmeden hemen önce kalan kopya baştan sona okunup karşılaştırılır (K2).
/// </summary>
public sealed class LastCopyRule : IKeepRule
{
    private volatile IReadOnlyList<TwinGroup> _groups = [];

    public IReadOnlyList<TwinGroup> Groups { get => _groups; set => _groups = value; }

    public string? Refuse(ChangeTarget target, IReadOnlyList<string> batch, bool final)
    {
        foreach (var g in _groups)
        {
            var going = g.Files.Where(f => Within(target.Path, f.Path)).ToList();
            if (going.Count == 0) continue;
            var staying = g.Files.Where(f => !batch.Any(b => Within(b, f.Path)) && !Within(target.Path, f.Path) && TwinFinder.Same(f) is not null).ToList();
            if (staying.Count == 0) return "twins.lastCopy";
            if (final && going.Any(f => File.Exists(LongPath.Extend(f.Path)) && !staying.Any(s => Equal(f.Path, s.Path)))) return "twins.differs";
        }
        return null;
    }

    private static bool Within(string outer, string path) =>
        path.StartsWith(outer, StringComparison.OrdinalIgnoreCase) && (path.Length == outer.Length || path[outer.Length] == '\\');

    private static bool Equal(string a, string b)
    {
        try
        {
            using var x = Open(a);
            using var y = Open(b);
            if (x.Length != y.Length) return false;
            byte[] p = new byte[1 << 20], q = new byte[1 << 20];
            for (int n; (n = x.ReadAtLeast(p, p.Length, throwOnEndOfStream: false)) > 0;)
                if (y.ReadAtLeast(q, n, throwOnEndOfStream: false) < n || !p.AsSpan(0, n).SequenceEqual(q.AsSpan(0, n))) return false;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static FileStream Open(string path) => new(LongPath.Extend(path), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1, FileOptions.SequentialScan);
}
