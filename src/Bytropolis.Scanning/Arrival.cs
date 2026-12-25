using Bytropolis.Core.Model;

namespace Bytropolis.Scanning;

/// <summary>İndirilenler'e yeni inen dosya (G3). Tarayıcı inerken geçici ad kullanır, bitince adını değiştirir; geliş o andır.</summary>
public static class Arrival
{
    /// <summary>Bundan büyük dosya gemiyle, küçüğü uçakla gelir.</summary>
    public const long Ship = 100L * 1024 * 1024;

    private static readonly HashSet<string> Unfinished = new(StringComparer.OrdinalIgnoreCase) { ".crdownload", ".part", ".partial", ".tmp", ".download", ".opdownload" };

    /// <summary>İnmesi biten dosyanın diskteki boyutu; yoksa null.</summary>
    public static long? Of(DiskTree tree, IEnumerable<TreeChange> changes, string downloads)
    {
        foreach (var c in changes)
        {
            if (c.Kind is not (ChangeKindOnDisk.Create or ChangeKindOnDisk.Rename) || !tree.IsValid(c.Id) || tree.IsDirectory(c.Id) || tree.Allocated(c.Id) <= 0) continue;
            if (Unfinished.Contains(Path.GetExtension(tree.Name(c.Id)))) continue;
            if (tree.PathOf(tree.Parent(c.Id)).TrimEnd('\\').Equals(downloads, StringComparison.OrdinalIgnoreCase)) return tree.Allocated(c.Id);
        }
        return null;
    }
}
