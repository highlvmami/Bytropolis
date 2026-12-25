namespace Bytropolis.Layout;

/// <summary>Sahnedeki işaretler. Aynı değerler city-web/src/packet.ts içinde de tanımlıdır.</summary>
[Flags]
public enum CityFlags : ushort
{
    None = 0,
    /// <summary>Tek dosya değil, birleştirilmiş küçük dosyalar.</summary>
    Apartment = 1,
    /// <summary>Tek dosya değil, birleştirilmiş küçük bir klasör.</summary>
    FolderBlock = 2,
    Cloud = 4,
    HardLink = 8,
    Link = 16,
    Fog = 32,
    Abandoned = 64,
    Protected = 128,
    /// <summary>Yeniden üretilebilir geliştirici çıktısı.</summary>
    Waste = 256,
    /// <summary>Bilinen önbellek veya geçici klasör.</summary>
    Temporary = 512,
    Caution = 1024,
    Downloading = 2048,
    Excluded = 4096,
}

public readonly record struct Rect(float X, float Z, float W, float D)
{
    public float Area => W * D;
    public Rect Inset(float g) => new(X + g, Z + g, Math.Max(0, W - 2 * g), Math.Max(0, D - 2 * g));
}

public readonly record struct Building(
    int Id, Rect Rect, float Height, byte Style, CityFlags Flags, long Size, int AgeDays, int Count, string Name, int District);

public readonly record struct District(
    int Id, int Parent, Rect Rect, byte Depth, CityFlags Flags, long Size, int Count, string Name);

public sealed record CityPlan(int RootId, float Side, IReadOnlyList<District> Districts, IReadOnlyList<Building> Buildings);

public sealed record PlanOptions
{
    public int Root { get; init; }
    public int MaxBuildings { get; init; } = 40_000;
    public bool UseLogicalSize { get; init; }
    public int AbandonedDays { get; init; } = 365;
    public DateTime NowUtc { get; init; } = DateTime.UtcNow;
    /// <summary>Klasörün kendi işareti. Alt klasör ve dosyalara miras kalır.</summary>
    public Func<int, CityFlags>? Tag { get; init; }
}
