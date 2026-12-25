using System.Text;
using Bytropolis.Core.Model;
using Bytropolis.Scanning;

namespace Bytropolis.Operations;

/// <summary>
/// Bir klasörün içindekilerin özeti. Şehirdeki ağaçtan ve diskten ayrı ayrı çıkarılır; ikisi aynı değilse klasör
/// taramadan beri değişmiştir ve ona dokunulmaz (D5).
/// </summary>
public sealed record FolderFacts(int Files, ulong Stamp, bool Unread, bool HasLink, bool HasCloudOnly, bool HasGit, bool HasWindows, long Bytes)
{
    /// <summary>Çağıran taraf ağaç kilidini tutar.</summary>
    public static FolderFacts Of(DiskTree tree, int folder)
    {
        var s = new Sum();
        s.Folder(tree.Has(folder, NodeFlags.AccessDenied | NodeFlags.Excluded));
        var stack = new Stack<(int Id, ulong Hash)>();
        stack.Push((folder, Seed));
        while (stack.TryPop(out var at))
            foreach (var c in tree.Children(at.Id))
            {
                var hash = Mix(at.Hash, tree.Name(c));
                s.Entry(hash, tree.Name(c), tree.Flags(c), tree.FileId(c), tree.Modified(c), tree.Logical(c));
                if (tree.IsDirectory(c) && !tree.Has(c, NodeFlags.Link)) { s.Folder(tree.Has(c, NodeFlags.AccessDenied | NodeFlags.Excluded)); stack.Push((c, hash)); }
            }
        return s.Result();
    }

    public static FolderFacts Of(string folder)
    {
        var s = new Sum();
        using var reader = new DirectoryReader();
        var entries = new List<DiskEntry>();
        var stack = new Stack<(string Path, ulong Hash, bool Cloud)>();
        stack.Push((folder, Seed, false));
        while (stack.TryPop(out var at))
        {
            s.Folder(reader.Read(at.Path, entries, at.Cloud) != ReadStatus.Ok);
            foreach (var e in entries)
            {
                var hash = Mix(at.Hash, e.Name);
                s.Entry(hash, e.Name, e.Flags, e.FileId, e.Modified, e.Logical);
                if (e.Name.Equals("ntoskrnl.exe", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(at.Path).Equals("System32", StringComparison.OrdinalIgnoreCase)) s.HasWindows = true;
                if (e.IsDirectory && (e.Flags & NodeFlags.Link) == 0) stack.Push((at.Path + "\\" + e.Name, hash, (e.Flags & NodeFlags.CloudSynced) != 0));
            }
        }
        return s.Result();
    }

    private const ulong Seed = 14695981039346656037;

    private static ulong Mix(ulong h, string name)
    {
        foreach (var c in name) h = (h ^ char.ToUpperInvariant(c)) * 1099511628211;
        return (h ^ '\\') * 1099511628211;
    }

    private sealed class Sum
    {
        private int _files;
        private ulong _stamp;
        private bool _unread, _link, _cloud, _git;
        private long _bytes;
        public bool HasWindows { get; set; }

        public void Folder(bool unread) => _unread |= unread;

        public void Entry(ulong hash, string name, NodeFlags flags, ulong fileId, long modified, long bytes)
        {
            var dir = (flags & NodeFlags.Directory) != 0;
            _link |= (flags & NodeFlags.Link) != 0;
            _cloud |= (flags & NodeFlags.CloudOnly) != 0;
            _git |= name.Equals(".git", StringComparison.OrdinalIgnoreCase);
            // Klasör tarihi içine bakmakla da değişebilir; adı ve kimliği yeter.
            var x = (hash ^ fileId * 0x9E3779B97F4A7C15 ^ (dir ? 1UL : (ulong)modified * 0xC2B2AE3D27D4EB4F)) * 0xFF51AFD7ED558CCD;
            _stamp += x ^ x >> 33; // sıradan bağımsız toplam
            if (dir) return;
            _files++;
            _bytes += bytes;
        }

        public FolderFacts Result() => new(_files, _stamp, _unread, _link, _cloud, _git, HasWindows, _bytes);
    }
}

/// <summary>Kullanıcının seçtiği, taramada görülen haliyle kayıt.</summary>
public sealed record ChangeTarget(string Path, bool IsDirectory, long Bytes, int Files, ulong FileId, long Size, long Modified, ulong Stamp)
{
    /// <summary>Çağıran taraf ağaç kilidini tutar.</summary>
    public static ChangeTarget From(DiskTree t, int id) => new(t.PathOf(id), t.IsDirectory(id), t.Allocated(id), t.FileCount(id), t.FileId(id),
        t.IsDirectory(id) || t.Has(id, NodeFlags.HardLinkExtra) ? -1 : t.Logical(id), t.Modified(id), t.IsDirectory(id) ? FolderFacts.Of(t, id).Stamp : 0);

    /// <summary>Yalnız yolu bilinen kayıt; kurallara sormak içindir, işleme verilirse kimliği tutmadığı için reddedilir.</summary>
    public static ChangeTarget Named(string path) => new(path, false, 0, 0, 0, -1, 0, 0);

    public string Name => System.IO.Path.GetFileName(Path);
}
