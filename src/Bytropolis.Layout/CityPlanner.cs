using Bytropolis.Core.Model;

namespace Bytropolis.Layout;

/// <summary>Ağacı şehre çevirir. Çağıran taraf <see cref="DiskTree.Gate"/> kilidini tutmalıdır.</summary>
public static class CityPlanner
{
    /// <summary>Bina, kendi parselinin bu oranını kaplar. Oran sabit olduğu için alan boyutla orantılı kalır.</summary>
    public const float Footprint = 0.84f;
    private const string ApartmentKey = "\0apartman";
    private const int MaxDepth = 24;

    public static float HeightOf(long bytes)
    {
        var mb = Math.Max(0, bytes) / 1048576.0;
        return (float)(0.6 + 0.65 * Math.Pow(Math.Log2(1 + mb), 1.25));
    }

    public static CityPlan Plan(DiskTree tree, PlanOptions options, PlanMemory? memory = null)
    {
        var ctx = new Context(tree, options, memory) { Threshold = FindThreshold(tree, options) };
        var rootPath = tree.PathOf(options.Root);
        var pieces = CountPieces(tree, options, ctx.Threshold);
        var side = Math.Clamp(MathF.Ceiling(MathF.Sqrt(pieces) * 7f / 20f) * 20f, 60f, 1600f);
        if (memory is not null)
        {
            // Birkaç dosya eklendi diye bütün şehrin ölçeği değişmesin.
            if (memory.Sides.TryGetValue(rootPath, out var old) && side / old is > 0.7f and < 1.4f) side = old;
            memory.Sides[rootPath] = side;
        }
        var flags = Inherited(tree, options, options.Root);
        ctx.PlaceFolder(options.Root, -1, new Rect(-side / 2, -side / 2, side, side), 0, flags, rootPath);
        return new CityPlan(options.Root, side, ctx.Districts, ctx.Buildings);
    }

    /// <summary>Küçük dosyalar apartmanının içini aynı parselde açar (S5).</summary>
    public static CityPlan PlanApartment(DiskTree tree, PlanOptions options, Rect area, long threshold, int max = 600)
    {
        var ctx = new Context(tree, options, null);
        var flags = Inherited(tree, options, options.Root);
        var items = new List<int>();
        foreach (var c in tree.Children(options.Root))
            if (ctx.Size(c) < threshold && tree.FileCount(c) > 0) items.Add(c);
        items.Sort((a, b) => ctx.Size(b).CompareTo(ctx.Size(a)));
        var shown = items.Take(max).ToList();
        var rects = Treemap.Layout([.. shown.Select(i => new Treemap.Item(tree.Name(i), Math.Max(1, ctx.Size(i))))], area, "", null);
        for (var i = 0; i < shown.Count; i++) 
        {
            if (tree.IsDirectory(shown[i])) ctx.PlaceBlock(shown[i], rects[i], flags, -1);
            else ctx.PlaceFile(shown[i], rects[i], flags, -1);
        }
        return new CityPlan(options.Root, Math.Max(area.W, area.D), [], ctx.Buildings);
    }

    /// <summary>
    /// Tek başına çizilecek en küçük dosya. Şehrin milyonda birinden küçük dosya görünmeyecek kadar ufak olduğu için
    /// apartmana girer (S5); dosya çoksa sınır, en büyük N dosya sığacak kadar yükselir.
    /// </summary>
    public static long FindThreshold(DiskTree tree, PlanOptions options)
    {
        Span<int> buckets = stackalloc int[1024];
        var files = 0;
        foreach (var id in tree.Walk(options.Root))
        {
            if (tree.IsDirectory(id)) continue;
            files++;
            buckets[Bucket(options.UseLogicalSize ? tree.Logical(id) : tree.Allocated(id))]++;
        }
        var floor = files < 500 ? 1 : Math.Max(1, (options.UseLogicalSize ? tree.Logical(options.Root) : tree.Allocated(options.Root)) / 1_000_000);
        if (files <= options.MaxBuildings) return floor;
        var sum = 0;
        for (var b = buckets.Length - 1; b >= 0; b--)
        {
            sum += buckets[b];
            if (sum > options.MaxBuildings) return Math.Max(floor, (long)Math.Pow(2, (b + 1) / 16.0));
        }
        return floor;
    }

    private static int Bucket(long size) => size <= 1 ? 0 : Math.Min(1023, (int)(Math.Log2(size) * 16));

    private static int CountPieces(DiskTree tree, PlanOptions o, long threshold)
    {
        var n = 0;
        foreach (var id in tree.Walk(o.Root))
            if ((o.UseLogicalSize ? tree.Logical(id) : tree.Allocated(id)) >= threshold) n++;
        return Math.Max(1, n);
    }

    private static CityFlags Inherited(DiskTree tree, PlanOptions o, int id)
    {
        var flags = CityFlags.None;
        if (o.Tag is null) return flags;
        for (var n = tree.Parent(id); n >= 0; n = tree.Parent(n)) flags |= o.Tag(n);
        return flags;
    }

    private sealed class Context(DiskTree tree, PlanOptions options, PlanMemory? memory)
    {
        public long Threshold { get; init; } = 1;
        public List<Building> Buildings { get; } = [];
        public List<District> Districts { get; } = [];

        public long Size(int id) => options.UseLogicalSize ? tree.Logical(id) : tree.Allocated(id);

        public void PlaceFolder(int id, int parentIndex, Rect rect, int depth, CityFlags inherited, string path)
        {
            var flags = inherited | (options.Tag?.Invoke(id) ?? 0) | FromNode(id);
            var index = Districts.Count;
            Districts.Add(new(id, parentIndex, rect, (byte)Math.Min(depth, 255), flags, Size(id), tree.FileCount(id), tree.Name(id)));
            var inherit = flags & (CityFlags.Protected | CityFlags.Waste | CityFlags.Temporary | CityFlags.Caution);

            var nodes = new List<int>();
            var items = new List<Treemap.Item>();
            long small = 0;
            int smallCount = 0, newest = int.MaxValue;
            foreach (var c in tree.Children(id))
            {
                var size = Size(c);
                if (tree.Has(c, NodeFlags.Rest) || size < Threshold && !tree.Has(c, NodeFlags.AccessDenied | NodeFlags.Excluded))
                {
                    if (tree.FileCount(c) == 0) continue;
                    small += size;
                    smallCount += tree.FileCount(c);
                    newest = Math.Min(newest, Age(c));
                    continue;
                }
                nodes.Add(c);
                // Boş ve erişilemeyen klasör de haritada görünsün diye küçük bir pay alır.
                items.Add(new(tree.Name(c), Math.Max(size, Math.Max(1, Size(id) / 2000))));
            }
            if (smallCount > 0)
            {
                nodes.Add(-1);
                items.Add(new(ApartmentKey, Math.Max(small, Math.Max(1, Size(id) / 2000))));
            }
            var gap = Math.Clamp(MathF.Min(rect.W, rect.D) * (depth == 0 ? 0.012f : 0.03f), 0.02f, 5f);
            var rects = Treemap.Layout([.. items], rect.Inset(gap), path, memory);
            for (var i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n < 0)
                {
                    Buildings.Add(new(id, Shrink(rects[i]), HeightOf(small), 0, inherit | CityFlags.Apartment, small, newest, smallCount, "", index));
                }
                else if (!tree.IsDirectory(n))
                {
                    PlaceFile(n, rects[i], inherit, index);
                }
                else if (depth + 1 < MaxDepth && (Size(n) >= Threshold * 3 || Threshold <= 1) && tree.FirstChild(n) >= 0 && Math.Min(rects[i].W, rects[i].D) > 0.35f)
                {
                    PlaceFolder(n, index, rects[i].Inset(gap * 0.5f), depth + 1, inherit, path + "\\" + tree.Name(n));
                }
                else
                {
                    PlaceBlock(n, rects[i], inherit, index);
                }
            }
        }

        public void PlaceBlock(int id, Rect rect, CityFlags inherited, int district)
        {
            var flags = inherited | (options.Tag?.Invoke(id) ?? 0) | FromNode(id) | CityFlags.FolderBlock;
            Buildings.Add(new(id, Shrink(rect), HeightOf(Size(id)), 0, flags, Size(id), Age(id), tree.FileCount(id), tree.Name(id), district));
        }

        public void PlaceFile(int id, Rect rect, CityFlags inherited, int district)
        {
            var size = Size(id);
            var age = Age(id);
            var flags = inherited | FromNode(id);
            if (age >= options.AbandonedDays) flags |= CityFlags.Abandoned;
            var name = tree.Name(id);
            if (name.EndsWith(".crdownload", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
                flags |= CityFlags.Downloading;
            Buildings.Add(new(id, Shrink(rect), HeightOf(size), (byte)tree.Category(id), flags, size, age, 1, name, district));
        }

        private int Age(int id)
        {
            var last = tree.LastUsed(id);
            return last <= 0 ? 0 : (int)Math.Clamp((options.NowUtc.Ticks - last) / TimeSpan.TicksPerDay, 0, 36500);
        }

        private CityFlags FromNode(int id)
        {
            var f = tree.Flags(id);
            var r = CityFlags.None;
            if ((f & NodeFlags.CloudOnly) != 0) r |= CityFlags.Cloud;
            if ((f & NodeFlags.HardLinkExtra) != 0) r |= CityFlags.HardLink;
            if ((f & NodeFlags.Link) != 0) r |= CityFlags.Link;
            if ((f & NodeFlags.AccessDenied) != 0) r |= CityFlags.Fog;
            if ((f & NodeFlags.Excluded) != 0) r |= CityFlags.Excluded;
            return r;
        }

        private static Rect Shrink(Rect r)
        {
            var (w, d) = (r.W * Footprint, r.D * Footprint);
            return new(r.X + (r.W - w) / 2, r.Z + (r.D - d) / 2, w, d);
        }
    }
}
