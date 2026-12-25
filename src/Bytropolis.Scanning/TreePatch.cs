using System.Runtime.InteropServices;
using Bytropolis.Core.Model;

namespace Bytropolis.Scanning;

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
