namespace Bytropolis.Core;

/// <summary>Kullanıcı ayarları. Bilinmeyen alan yok sayılır, eksik alan varsayılanı alır.</summary>
public sealed record AppSettings
{
    public int Schema { get; init; } = 1;
    public string Language { get; init; } = "system";
    /// <summary>system, light, dark</summary>
    public string Theme { get; init; } = "system";
    /// <summary>miniature, modern, neon, pastel, winter, desert, space, medieval</summary>
    public string CityTheme { get; init; } = "miniature";
    /// <summary>low, medium, high, auto</summary>
    public string Quality { get; init; } = "auto";
    public bool ColorBlind { get; init; }
    /// <summary>type, age, size, removable</summary>
    public string ColorMode { get; init; } = "type";
    public bool ShowLogicalSize { get; init; }
    public bool ReduceMotion { get; init; }
    public bool LiveWatch { get; init; } = true;
    public bool DayNight { get; init; } = true;
    public bool Weather { get; init; } = true;
    public bool Traffic { get; init; } = true;
    /// <summary>Şehrin çevresindeki ada ve sokak ağaçları.</summary>
    public bool Scenery { get; init; } = true;
    public bool Sound { get; init; }
    public bool Tray { get; init; }
    public int AbandonedDays { get; init; } = 365;
    public IReadOnlyList<string> Excluded { get; init; } = [];
    public IReadOnlyList<string> UserProtected { get; init; } = [];
    public IReadOnlyList<Bookmark> Bookmarks { get; init; } = [];
    public bool AutoUpdate { get; init; } = true;
    /// <summary>stable, beta</summary>
    public string Channel { get; init; } = "stable";
    public string? SkippedVersion { get; init; }
    public DateTimeOffset? LastUpdateCheck { get; init; }
    public string? LastSeenVersion { get; init; }
    public bool TourDone { get; init; }
    public string? LastTarget { get; init; }
    public int SnapshotLimitMb { get; init; } = 200;
    public int SnapshotMinFileMb { get; init; } = 10;
    public IReadOnlyList<string> Badges { get; init; } = [];
    public long CleanedBytes { get; init; }
    /// <summary>Boş alan bunun altına inince uyarılır; 0 kapatır.</summary>
    public int LowSpaceGb { get; init; } = 10;
    public bool WeeklySummary { get; init; } = true;
    public DateTimeOffset? LastWeekly { get; init; }
}

public sealed record Bookmark(string Path, string Name);
