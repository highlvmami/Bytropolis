using System.Numerics;

namespace Bytropolis.Duplicates;

/// <summary>Bir fotoğrafın görünüş izi (T4): komşu bölgelerin hangisi daha aydınlık, yatay ve dikey; bir de ortalama renk.</summary>
public sealed record PhotoMark(ulong Across, ulong Down, int R, int G, int B)
{
    private const int Side = 9;
    /// <summary>128 bitte bu kadar fark aynı karenin yeniden çekimi, küçültülmüşü ya da hafif düzenlenmişidir; ilgisiz iki fotoğraf 64 dolayındadır.</summary>
    private const int Near = 14;
    private const int NearColor = 24;

    /// <param name="bgra">Piksel başına dört bayt, satır arası boşluksuz.</param>
    /// <returns>Düz renkli görüntüde null: orada iz gürültüden ibarettir.</returns>
    public static PhotoMark? Of(ReadOnlySpan<byte> bgra, int width, int height)
    {
        if (width < Side || height < Side) return null;
        Span<long> light = stackalloc long[Side * Side];
        long r = 0, g = 0, b = 0;
        for (var cy = 0; cy < Side; cy++)
            for (var cx = 0; cx < Side; cx++)
            {
                int x0 = cx * width / Side, x1 = (cx + 1) * width / Side, y0 = cy * height / Side, y1 = (cy + 1) * height / Side;
                long cr = 0, cg = 0, cb = 0, n = (long)(x1 - x0) * (y1 - y0);
                for (var y = y0; y < y1; y++)
                    for (var x = x0; x < x1; x++)
                    {
                        var p = (y * width + x) * 4;
                        (cb, cg, cr) = (cb + bgra[p], cg + bgra[p + 1], cr + bgra[p + 2]);
                    }
                light[cy * Side + cx] = (cr * 299 + cg * 587 + cb * 114) / n;
                (r, g, b) = (r + cr / n, g + cg / n, b + cb / n);
            }
        long low = long.MaxValue, high = 0;
        foreach (var l in light) (low, high) = (Math.Min(low, l), Math.Max(high, l));
        if (high - low < 16_000) return null;
        ulong across = 0, down = 0;
        for (var y = 0; y < Side - 1; y++)
            for (var x = 0; x < Side - 1; x++)
            {
                var bit = 1UL << (y * 8 + x);
                if (light[y * Side + x] > light[y * Side + x + 1]) across |= bit;
                if (light[y * Side + x] > light[(y + 1) * Side + x]) down |= bit;
            }
        const int cells = Side * Side;
        return new(across, down, (int)(r / cells), (int)(g / cells), (int)(b / cells));
    }

    public bool Resembles(PhotoMark o) =>
        BitOperations.PopCount(Across ^ o.Across) + BitOperations.PopCount(Down ^ o.Down) <= Near
        && Math.Abs(R - o.R) <= NearColor && Math.Abs(G - o.G) <= NearColor && Math.Abs(B - o.B) <= NearColor;

    /// <summary>Benzeyenleri toplar. Herkes grubun ilkine benzer; a b'ye, b c'ye benziyor diye ilgisiz a ile c bir araya gelmez.</summary>
    public static List<List<int>> Group(IReadOnlyList<PhotoMark?> marks, CancellationToken cancel = default)
    {
        var groups = new List<List<int>>();
        var taken = new bool[marks.Count];
        for (var i = 0; i < marks.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            if (taken[i] || marks[i] is not { } first) continue;
            var group = new List<int> { i };
            for (var j = i + 1; j < marks.Count; j++)
                if (!taken[j] && marks[j] is { } m && first.Resembles(m)) { taken[j] = true; group.Add(j); }
            if (group.Count > 1) groups.Add(group);
        }
        return groups;
    }
}
