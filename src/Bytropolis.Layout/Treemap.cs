namespace Bytropolis.Layout;

/// <summary>Kareye yakın (squarified) treemap. Bruls, Huizing ve van Wijk'in yöntemi.</summary>
internal static class Treemap
{
    internal readonly record struct Item(string Key, double Weight);

    /// <summary>Bir mahalle bu orandan ince olursa eski düzen bırakılır.</summary>
    private const float WorstAspect = 7f;

    public static Rect[] Layout(Item[] items, Rect area, string folder, PlanMemory? memory)
    {
        if (items.Length == 0) return [];
        if (memory is null) return Place(items, area, Fresh(items, area));
        if (memory.Folders.TryGetValue(folder, out var rows))
        {
            rows = Adapt(rows, items);
            var rects = Place(items, area, rows);
            if (rows.Count > 0 && Acceptable(items, rects))
            {
                memory.Folders[folder] = rows;
                return rects;
            }
        }
        rows = Fresh(items, area);
        memory.Folders[folder] = rows;
        return Place(items, area, rows);
    }

    private static List<PlanMemory.Row> Fresh(Item[] items, Rect area)
    {
        // Ölçü değil ölçü basamağı sıralanır: birkaç KB'lık fark komşuların yerini değiştirmesin.
        var sorted = items
            .OrderByDescending(i => Math.Round(Math.Log2(Math.Max(i.Weight, 1)) * 2))
            .ThenBy(i => i.Key, StringComparer.Ordinal).ToArray();
        var total = sorted.Sum(i => i.Weight);
        var scale = total > 0 ? area.Area / total : 0;
        double x = area.X, z = area.Z, w = area.W, d = area.D;
        var rows = new List<PlanMemory.Row>();
        for (var i = 0; i < sorted.Length;)
        {
            var side = Math.Min(w, d);
            double sum = 0, min = double.MaxValue, max = 0, best = double.MaxValue;
            var end = i;
            while (end < sorted.Length)
            {
                var a = sorted[end].Weight * scale;
                var (s2, mn, mx) = (sum + a, Math.Min(min, a), Math.Max(max, a));
                var worst = s2 <= 0 || mn <= 0 ? double.MaxValue
                    : Math.Max(side * side * mx / (s2 * s2), s2 * s2 / (side * side * mn));
                if (end > i && worst > best) break;
                (sum, min, max, best) = (s2, mn, mx, worst);
                end++;
            }
            var horizontal = w < d;
            rows.Add(new([.. sorted[i..end].Select(k => k.Key)], horizontal));
            var thick = side > 0 ? sum / side : 0;
            if (horizontal) { z += thick; d = Math.Max(0, d - thick); }
            else { x += thick; w = Math.Max(0, w - thick); }
            i = end;
        }
        return rows;
    }

    private static List<PlanMemory.Row> Adapt(List<PlanMemory.Row> rows, Item[] items)
    {
        var alive = items.Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
        var weight = items.ToDictionary(i => i.Key, i => i.Weight, StringComparer.Ordinal);
        var result = new List<PlanMemory.Row>(rows.Count);
        foreach (var r in rows)
        {
            var keep = r.Keys.Where(alive.Remove).ToList();
            if (keep.Count > 0) result.Add(r with { Keys = keep });
        }
        if (result.Count == 0) return result;
        // Yeni gelen, en hafif satıra eklenir: yalnız o satırın komşuları kıpırdar.
        foreach (var k in alive.Order(StringComparer.Ordinal))
            result.MinBy(r => r.Keys.Sum(x => weight.GetValueOrDefault(x)))!.Keys.Add(k);
        return result;
    }

    private static Rect[] Place(Item[] items, Rect area, List<PlanMemory.Row> rows)
    {
        var index = new Dictionary<string, int>(items.Length, StringComparer.Ordinal);
        for (var i = 0; i < items.Length; i++) index[items[i].Key] = i;
        var result = new Rect[items.Length];
        var left = items.Sum(i => i.Weight);
        double x = area.X, z = area.Z, w = area.W, d = area.D;
        foreach (var row in rows)
        {
            var sum = row.Keys.Sum(k => items[index[k]].Weight);
            var share = left > 0 ? Math.Min(1, sum / left) : 0;
            var thick = (row.Horizontal ? d : w) * share;
            double at = 0;
            foreach (var k in row.Keys)
            {
                var i = index[k];
                var len = sum > 0 ? items[i].Weight / sum * (row.Horizontal ? w : d) : 0;
                result[i] = row.Horizontal
                    ? new((float)(x + at), (float)z, (float)len, (float)thick)
                    : new((float)x, (float)(z + at), (float)thick, (float)len);
                at += len;
            }
            if (row.Horizontal) { z += thick; d -= thick; } else { x += thick; w -= thick; }
            left -= sum;
        }
        return result;
    }

    private static bool Acceptable(Item[] items, Rect[] rects)
    {
        var total = rects.Sum(r => r.Area);
        foreach (var r in rects)
        {
            if (r.Area < total * 0.01f) continue;
            var (a, b) = (Math.Max(r.W, r.D), Math.Min(r.W, r.D));
            if (b <= 0 || a / b > WorstAspect) return false;
        }
        return items.Length == rects.Length;
    }
}
