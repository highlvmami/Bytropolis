namespace Bytropolis.Core.Model;

public sealed record SearchFilter
{
    public string Text { get; init; } = "";
    public IReadOnlySet<int> Categories { get; init; } = new HashSet<int>();
    public long MinBytes { get; init; }
    public int OlderDays { get; init; }
    public int NewerDays { get; init; }
    public int Root { get; init; }
    public bool IsActive => Text.Length > 0 || Categories.Count > 0 || MinBytes > 0 || OlderDays > 0 || NewerDays > 0;
    /// <summary>Yalnız metin varsa klasörler de eşleşir; tür ve tarih süzgeçleri dosya içindir.</summary>
    public bool FilesOnly => Categories.Count > 0 || OlderDays > 0 || NewerDays > 0;
}

/// <summary>Ağaç üstünde arama ve sıralama. Çağıran taraf kilidi tutar.</summary>
public static class TreeQuery
{
    public static List<int> Search(DiskTree tree, SearchFilter f, DateTime nowUtc)
    {
        var result = new List<int>();
        if (!f.IsActive) return result;
        var text = f.Text;
        var folded = Fold(text);
        var foldNames = text.AsSpan().IndexOfAny("iıİI") >= 0;
        var older = nowUtc.AddDays(-f.OlderDays).Ticks;
        var newer = nowUtc.AddDays(-f.NewerDays).Ticks;
        foreach (var id in tree.Walk(f.Root))
        {
            if (id == f.Root) continue;
            var dir = tree.IsDirectory(id);
            if (dir && f.FilesOnly) continue;
            if (tree.Allocated(id) < f.MinBytes) continue;
            if (f.Categories.Count > 0 && !f.Categories.Contains((int)tree.Category(id))) continue;
            if (f.OlderDays > 0 && tree.LastUsed(id) > older) continue;
            if (f.NewerDays > 0 && tree.Modified(id) < newer) continue;
            if (text.Length > 0 && !tree.Name(id).Contains(text, StringComparison.OrdinalIgnoreCase) &&
                !(foldNames && Fold(tree.Name(id)).Contains(folded, StringComparison.Ordinal))) continue;
            result.Add(id);
        }
        return result;
    }

    /// <summary>En büyük N düğüm, büyükten küçüğe.</summary>
    public static List<int> Largest(DiskTree tree, int root, int count, Func<int, bool> accept)
    {
        var heap = new PriorityQueue<int, long>(count + 1);
        foreach (var id in tree.Walk(root))
        {
            if (id == root) continue;
            var size = tree.Allocated(id);
            if (size <= 0 || heap.Count == count && heap.TryPeek(out _, out var least) && size <= least) continue;
            if (!accept(id)) continue;
            heap.Enqueue(id, size);
            if (heap.Count > count) heap.Dequeue();
        }
        var list = new List<int>(heap.Count);
        while (heap.TryDequeue(out var id, out _)) list.Add(id);
        list.Reverse();
        return list;
    }

    public static (long Bytes, int Files)[] ByCategory(DiskTree tree, int root)
    {
        var r = new (long Bytes, int Files)[10];
        foreach (var id in tree.Walk(root))
        {
            if (tree.IsDirectory(id)) continue;
            ref var c = ref r[(int)tree.Category(id)];
            c = (c.Bytes + tree.Allocated(id), c.Files + 1);
        }
        return r;
    }

    /// <summary>Türkçe İ, I, ı ve i aramada aynı sayılır.</summary>
    private static string Fold(string s) => s.Replace('İ', 'i').Replace('I', 'i').Replace('ı', 'i').ToLowerInvariant();
}
