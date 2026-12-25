using System.Runtime.InteropServices;
using Bytropolis.Core.Model;

namespace Bytropolis.Scanning;

public enum ChangeKindOnDisk { Create, Grow, Delete, Rename, Move }

/// <param name="Delta">Diskteki alan farkı.</param>
public readonly record struct TreeChange(ChangeKindOnDisk Kind, int Id, long Delta);

/// <summary>Ağacı baştan taramadan diskteki tek bir yerin güncel haliyle düzeltir. Okuma kilit dışında, yazma kilit içinde yapılır.</summary>
public static class TreePatch
{
    /// <summary>Yolu yeniden okur: yeni kaydı ekler, değişeni günceller, kaybolanı çıkarır. Kaydın kimliğini, yoksa -1 döner.</summary>
    public static int Refresh(DiskTree tree, string path, Func<string, string, bool>? excluded = null)
    {
        var parent = Path.GetDirectoryName(path);
        if (parent is null) return -1;
        var entry = FileProbe.ReadEntry(path);
        List<(string Relative, List<DiskEntry> Entries, bool Denied)>? inside = null;
        if (entry is { } e && Enter(e.Flags) && excluded?.Invoke(parent, e.Name) != true)
        {
            lock (tree.Gate) if (tree.Find(path) is >= 0 and var known && tree.IsDirectory(known)) return known;
            inside = ReadAll(path, (e.Flags & NodeFlags.CloudSynced) != 0, excluded);
        }
        lock (tree.Gate)
        {
            var id = tree.Find(path);
            if (entry is not { } found) { if (id > 0) tree.Remove(id); return -1; }
            if (id > 0 && tree.IsDirectory(id) == found.IsDirectory)
            {
                if (found.IsDirectory) return id;
                // İkinci hard link'in alanı yine sayılmaz.
                found.Flags |= tree.Flags(id) & NodeFlags.HardLinkExtra;
                tree.UpdateFile(id, found);
                return id;
            }
            if (id > 0) tree.Remove(id);
            var under = tree.Find(parent);
            if (under < 0 || !tree.IsDirectory(under)) return -1;
            if (excluded?.Invoke(parent, found.Name) == true) { found.Flags |= NodeFlags.Excluded; found.Logical = found.Allocated = 0; }
            id = tree.Add(under, found);
            if (inside is not null) Graft(tree, id, inside);
            return id;
        }
    }

    /// <summary>Klasörün altını baştan okur (olay kaçınca, C7).</summary>
    public static void Reload(DiskTree tree, string folder, Func<string, string, bool>? excluded = null)
    {
        if (!Directory.Exists(LongPath.Extend(folder))) { Refresh(tree, folder, excluded); return; }
        var inside = ReadAll(folder, false, excluded);
        lock (tree.Gate)
        {
            var id = tree.Find(folder);
            if (id < 0) return;
            tree.Clear(id);
            Graft(tree, id, inside);
        }
    }

    /// <summary>
    /// Bir grup yolu diskin bugünkü haline getirir. Kaybolan bir kayıt aynı dosya kimliğiyle başka yerde belirdiyse
    /// taşınmış ya da yeniden adlandırılmış sayılır, içi baştan okunmaz.
    /// </summary>
    /// <param name="removing">Kayıt çıkarılmadan hemen önce, ağaç kilidi altında çağrılır.</param>
    public static List<TreeChange> Apply(DiskTree tree, IReadOnlyCollection<string> paths, Func<string, string, bool>? excluded = null, Action<int>? removing = null)
    {
        var changes = new List<TreeChange>();
        var seen = paths.OrderBy(p => p.Length).Select(p => (Path: p, Entry: FileProbe.ReadEntry(p, out var links), Links: links)).ToList();
        var folders = new List<string>();
        var movedFolders = new List<string>();
        lock (tree.Gate)
        {
            var gone = new Dictionary<ulong, int>();
            var lost = new List<int>();
            foreach (var (path, entry, _) in seen)
            {
                if (tree.Find(path) is not (> 0 and var id)) continue;
                if (entry is not null && entry.Value.IsDirectory == tree.IsDirectory(id) && (!entry.Value.IsDirectory || entry.Value.FileId == tree.FileId(id))) continue;
                lost.Add(id);
                if (tree.FileId(id) != 0) gone.TryAdd(tree.FileId(id), id);
            }
            foreach (var (path, entry, links) in seen)
            {
                if (entry is not { } e || Path.GetDirectoryName(path) is not { } folder || tree.Find(folder) is not (>= 0 and var parent) || !tree.IsDirectory(parent)) continue;
                if (tree.Has(parent, NodeFlags.Excluded | NodeFlags.Link | NodeFlags.CloudOnly)) continue;
                var id = tree.Find(path);
                if (id > 0 && !lost.Contains(id))
                {
                    if (e.IsDirectory) continue;
                    var before = tree.Allocated(id);
                    e.Flags |= tree.Flags(id) & (NodeFlags.HardLinkExtra | NodeFlags.Excluded);
                    if ((e.Flags & NodeFlags.Excluded) != 0) continue;
                    tree.UpdateFile(id, e);
                    if (tree.Allocated(id) != before) changes.Add(new(ChangeKindOnDisk.Grow, id, tree.Allocated(id) - before));
                    continue;
                }
                if (e.FileId != 0 && gone.TryGetValue(e.FileId, out var from) && tree.IsValid(from) && tree.IsDirectory(from) == e.IsDirectory && !tree.IsUnder(parent, from))
                {
                    var moved = tree.Parent(from) != parent;
                    if (moved) tree.Move(from, parent);
                    tree.Rename(from, e.Name);
                    if (!e.IsDirectory) { e.Flags |= tree.Flags(from) & NodeFlags.HardLinkExtra; tree.UpdateFile(from, e); }
                    lost.Remove(from);
                    gone.Remove(e.FileId);
                    if (e.IsDirectory) movedFolders.Add(path);
                    changes.Add(new(moved ? ChangeKindOnDisk.Move : ChangeKindOnDisk.Rename, from, 0));
                    continue;
                }
                if (excluded?.Invoke(folder, e.Name) == true) { e.Flags |= NodeFlags.Excluded; e.Logical = e.Allocated = 0; }
                if (Enter(e.Flags)) { folders.Add(path); continue; }
                // Birden çok yolu olan dosyanın alanı büyük olasılıkla zaten sayıldı; sonraki tarama kesinleştirir.
                if (!e.IsDirectory && links > 1) e.Flags |= NodeFlags.HardLinkExtra;
                id = tree.Add(parent, e);
                changes.Add(new(ChangeKindOnDisk.Create, id, tree.Allocated(id)));
            }
            foreach (var id in lost)
            {
                if (!tree.IsValid(id)) continue;
                removing?.Invoke(id);
                changes.Add(new(ChangeKindOnDisk.Delete, id, -tree.Allocated(id)));
                tree.Remove(id);
            }
        }
        // Klasör adı değişmeden hemen önce içinde olanlar eski yolla bildirilir ve o yol artık yoktur; içi yeniden okunur.
        foreach (var path in movedFolders) Reload(tree, path, excluded);
        // Yeni klasörün içi kilit dışında okunur; üstü eklenmiş olan ikinci kez okunmaz.
        foreach (var path in folders)
        {
            lock (tree.Gate) if (tree.Find(path) > 0) continue;
            if (Refresh(tree, path, excluded) is > 0 and var id) changes.Add(new(ChangeKindOnDisk.Create, id, tree.Allocated(id)));
        }
        return changes;
    }

    private static bool Enter(NodeFlags f) => (f & NodeFlags.Directory) != 0 && (f & (NodeFlags.Link | NodeFlags.Excluded | NodeFlags.CloudOnly)) == 0;

    private static List<(string, List<DiskEntry>, bool)> ReadAll(string folder, bool cloud, Func<string, string, bool>? excluded)
    {
        var all = new List<(string, List<DiskEntry>, bool)>();
        using var reader = new DirectoryReader();
        var seen = new HashSet<ulong>();
        var queue = new Queue<(string Relative, bool Cloud)>();
        queue.Enqueue(("", cloud));
        while (queue.TryDequeue(out var at))
        {
            var path = at.Relative.Length == 0 ? folder : folder.TrimEnd('\\') + "\\" + at.Relative;
            var entries = new List<DiskEntry>();
            var status = reader.Read(path, entries, at.Cloud);
            foreach (ref var e in CollectionsMarshal.AsSpan(entries))
            {
                if (excluded?.Invoke(path, e.Name) == true) { e.Flags |= NodeFlags.Excluded; e.Logical = e.Allocated = 0; }
                if (!e.IsDirectory && e.FileId != 0 && !seen.Add(e.FileId)) e.Flags |= NodeFlags.HardLinkExtra;
                if (Enter(e.Flags)) queue.Enqueue((at.Relative.Length == 0 ? e.Name : at.Relative + "\\" + e.Name, (e.Flags & NodeFlags.CloudSynced) != 0));
            }
            all.Add((at.Relative, entries, status is ReadStatus.Denied or ReadStatus.Failed));
        }
        return all;
    }

    private static void Graft(DiskTree tree, int root, List<(string Relative, List<DiskEntry> Entries, bool Denied)> inside)
    {
        var ids = new Dictionary<string, int>(StringComparer.Ordinal) { [""] = root };
        foreach (var (relative, entries, denied) in inside)
        {
            var id = ids[relative];
            if (denied) tree.SetFlag(id, NodeFlags.AccessDenied);
            if (entries.Count == 0) continue;
            var first = tree.AddChildren(id, CollectionsMarshal.AsSpan(entries));
            for (var i = 0; i < entries.Count; i++)
                if (Enter(entries[i].Flags)) ids[relative.Length == 0 ? entries[i].Name : relative + "\\" + entries[i].Name] = first + i;
        }
    }
}
