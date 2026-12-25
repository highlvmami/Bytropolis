using Bytropolis.Core.Rules;

namespace Bytropolis.Operations;

public enum Risk { Low, Caution, High }

/// <summary>Kaydın sepette ve onayda gösterilecek uyarıları (D10, D11, Y5). Metin anahtarları döner.</summary>
public sealed class Warnings(FolderRules rules, IReadOnlyList<string> cloudRoots)
{
    /// <summary>Bilgisayardaki OneDrive klasörleri.</summary>
    public static IReadOnlyList<string> CloudRoots() =>
        [.. new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }.Select(Environment.GetEnvironmentVariable).OfType<string>().Where(p => p.Length > 3)
            .Select(p => p.TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <param name="regenerable">Yanında proje dosyası olan, yeniden üretilebilir çıktı klasörü.</param>
    public (Risk Risk, IReadOnlyList<string> Keys) For(string path, Zone zone, bool regenerable, bool hasGit, bool synced)
    {
        var keys = new List<string>();
        var risk = regenerable || rules.IsInsideCache(path) ? Risk.Low : Risk.Caution;
        if (synced || cloudRoots.Any(r => path.Equals(r, StringComparison.OrdinalIgnoreCase) || path.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase))) { keys.Add("warn.cloud"); risk = Risk.High; }
        if (hasGit) { keys.Add("warn.git"); risk = Risk.High; }
        else if (!regenerable && InRepository(path)) { keys.Add("warn.project"); risk = Max(risk, Risk.Caution); }
        if (zone == Zone.Caution) { keys.Add("warn.appData"); risk = Risk.High; }
        return (risk, keys);
    }

    private static Risk Max(Risk a, Risk b) => a > b ? a : b;

    private static bool InRepository(string path)
    {
        for (var p = Path.GetDirectoryName(path); p is { Length: > 3 }; p = Path.GetDirectoryName(p))
            if (Path.Exists(p + "\\.git")) return true;
        return false;
    }
}
