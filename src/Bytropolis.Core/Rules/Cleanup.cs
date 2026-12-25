using Bytropolis.Core.Model;

namespace Bytropolis.Core.Rules;

/// <summary>En risksizden en risklisine. Sıra, "yer aç" önerisinin sırasıdır.</summary>
public enum CleanupKind { Temporary, Rebuildable, Installer, Empty, Abandoned }

/// <param name="Note">Neden önerildiğini anlatan metnin anahtarı; yoksa null.</param>
public readonly record struct CleanupItem(int Id, CleanupKind Kind, string? Note);

/// <summary>Temizlik önerileri (T1, T2, T5). Yalnız ağaca bakar ve yalnız önerir: seçmek, onaylamak ve son denetim başka yerdedir.</summary>
public sealed class Cleanup(DiskTree tree, FolderRules rules, DateTime nowUtc)
{
    private const long BigFile = 50L * 1024 * 1024;
    private const NodeFlags Untouchable = NodeFlags.Link | NodeFlags.CloudOnly | NodeFlags.AccessDenied | NodeFlags.Excluded;
    private static readonly HashSet<string> Setups = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".msi", ".msix", ".msixbundle", ".appx", ".iso", ".img", ".zip", ".rar", ".7z", ".cab" };

    public int AbandonedDays { get; init; } = 365;
    /// <summary>İçine hiç bakılmayan yer: yasak bölgeler.</summary>
    public Func<int, bool> Closed { get; init; } = _ => false;
    /// <summary>Silinebilir yer.</summary>
    public Func<int, bool> Allowed { get; init; } = _ => true;
    /// <summary>Uygulama verisi sayılmayan, kullanıcının kendi yeri.</summary>
    public Func<int, bool> Personal { get; init; } = _ => true;
    public Func<int, bool> Downloads { get; init; } = _ => false;

    private readonly List<CleanupItem> _found = [];

    public IReadOnlyList<CleanupItem> Find()
    {
        Folder(DiskTree.Root, downloads: false, program: false);
        return _found;
    }

    private bool Older(long ticks, int days) => ticks > 0 && nowUtc.Ticks - ticks >= TimeSpan.TicksPerDay * days;

    private void Folder(int folder, bool downloads, bool program)
    {
        // Yanında program dosyası olan video ya da arşiv o programın parçasıdır, terk edilmiş sayılmaz.
        if (!downloads && !program)
            foreach (var c in tree.Children(folder))
                if (!tree.IsDirectory(c) && Path.GetExtension(tree.Name(c)) is { } e && (e.Equals(".exe", StringComparison.OrdinalIgnoreCase) || e.Equals(".dll", StringComparison.OrdinalIgnoreCase))) { program = true; break; }
        foreach (var c in tree.Children(folder))
        {
            if (tree.Has(c, Untouchable)) continue;
            if (tree.IsDirectory(c)) Directory(c, downloads, program);
            else File(c, downloads, program);
        }
    }

    private void Directory(int id, bool downloads, bool program)
    {
        if (Closed(id)) return;
        var rule = rules.Classify(tree, id);
        if (rule.Kind == FolderKind.Temporary)
        {
            // Temp klasörünün kendisi kalır; içinden bir gündür dokunulmayanlar önerilir.
            if (Allowed(id)) { if (tree.Allocated(id) > 0) _found.Add(new(id, CleanupKind.Temporary, rule.TextKey)); }
            else
                foreach (var c in tree.Children(id))
                    if (!tree.Has(c, Untouchable) && tree.Allocated(c) > 0 && Older(Newest(c), 1) && Allowed(c)) _found.Add(new(c, CleanupKind.Temporary, rule.TextKey));
            return;
        }
        if (rule.Kind == FolderKind.Regenerable)
        {
            if (tree.Allocated(id) > 0 && Older(Newest(id), 30) && Allowed(id)) _found.Add(new(id, CleanupKind.Rebuildable, rule.TextKey));
            return;
        }
        // Noktayla başlayan klasörler programlarındır; .git içindeki boş klasörler bile gereklidir.
        if (tree.Name(id).StartsWith('.')) return;
        if (IsEmpty(id) && Personal(id) && Allowed(id)) { _found.Add(new(id, CleanupKind.Empty, null)); return; }
        Folder(id, downloads || Downloads(id), program);
    }

    private void File(int id, bool downloads, bool program)
    {
        if (tree.Allocated(id) <= 0) return;
        var used = tree.LastUsed(id);
        if (downloads && Older(used, 90) && Setups.Contains(Path.GetExtension(tree.Name(id)))) { if (Allowed(id)) _found.Add(new(id, CleanupKind.Installer, null)); return; }
        if (program || tree.Allocated(id) < BigFile || !Older(used, AbandonedDays)) return;
        if (tree.Category(id) is not (FileCategory.Video or FileCategory.Image or FileCategory.Audio or FileCategory.Document or FileCategory.Archive or FileCategory.DiskImage)) return;
        if (Personal(id) && Allowed(id)) _found.Add(new(id, CleanupKind.Abandoned, null));
    }

    /// <summary>İçinde hiçbir dosya yoktur ve okunamayan, bağ olan ya da yeni açılmış bir yer de yoktur.</summary>
    private bool IsEmpty(int id)
    {
        if (tree.FileCount(id) > 0) return false;
        foreach (var n in tree.Walk(id)) if (!tree.IsDirectory(n) || tree.Has(n, Untouchable) || !Older(tree.Modified(n), 1) || n != id && tree.Name(n).StartsWith('.')) return false;
        return true;
    }

    private long Newest(int id)
    {
        long newest = 0;
        foreach (var n in tree.Walk(id)) newest = Math.Max(newest, Math.Max(tree.Modified(n), tree.Created(n)));
        return newest;
    }
}
