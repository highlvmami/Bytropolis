namespace Bytropolis.Core.Rules;

/// <summary>Sistemden öğrenilen yerler. Hiçbir yol koda yazılmaz (Y2). Testler sahtesini verir.</summary>
public sealed record KnownLocations
{
    public required string Windows { get; init; }
    public required IReadOnlyList<string> ProgramFolders { get; init; }
    public required string ProgramData { get; init; }
    public required string Profile { get; init; }
    public required string LocalAppData { get; init; }
    public required string RoamingAppData { get; init; }
    public required string Temp { get; init; }
    /// <summary>Belgeler, Masaüstü gibi kabuk klasörleri. İçleri serbesttir, kendileri silinemez.</summary>
    public IReadOnlyList<string> ShellFolders { get; init; } = [];
    /// <summary>Bytropolis'in kurulum ve veri klasörleri.</summary>
    public IReadOnlyList<string> Own { get; init; } = [];

    public static KnownLocations FromSystem()
    {
        static string F(Environment.SpecialFolder f) => Environment.GetFolderPath(f, Environment.SpecialFolderOption.DoNotVerify).TrimEnd('\\');
        var app = AppContext.BaseDirectory.TrimEnd('\\');
        // Kurulu sürümde uygulama "current" altında durur; kurulumun kökü bir üsttedir.
        var install = Path.GetFileName(app).Equals("current", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(app)! : app;
        return new()
        {
            Windows = F(Environment.SpecialFolder.Windows),
            ProgramFolders = [.. new[] { F(Environment.SpecialFolder.ProgramFiles), F(Environment.SpecialFolder.ProgramFilesX86), Environment.GetEnvironmentVariable("ProgramW6432") ?? "" }
                .Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)],
            ProgramData = F(Environment.SpecialFolder.CommonApplicationData),
            Profile = F(Environment.SpecialFolder.UserProfile),
            LocalAppData = F(Environment.SpecialFolder.LocalApplicationData),
            RoamingAppData = F(Environment.SpecialFolder.ApplicationData),
            Temp = Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
            ShellFolders = [.. new[]
            {
                F(Environment.SpecialFolder.DesktopDirectory), F(Environment.SpecialFolder.MyDocuments), F(Environment.SpecialFolder.MyPictures),
                F(Environment.SpecialFolder.MyMusic), F(Environment.SpecialFolder.MyVideos), F(Environment.SpecialFolder.UserProfile) + "\\Downloads",
            }.Where(p => p.Length > 3)],
            Own = [install, AppPaths.Data.TrimEnd('\\')],
        };
    }
}
