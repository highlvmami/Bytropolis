using System.Text.RegularExpressions;

namespace Bytropolis.Core;

/// <summary>"Yenilikler" kartının içeriği CHANGELOG.md dosyasından gelir (G12).</summary>
public static partial class Changelog
{
    /// <summary>Verilen sürümün satırları; o sürüm yazılmamışsa henüz yayımlanmamış bölüm.</summary>
    public static IReadOnlyList<string> Section(string changelog, string version)
    {
        var parts = HeadingPattern().Split(changelog.Replace("\r", ""));
        for (var pass = 0; pass < 2; pass++)
            for (var i = 1; i + 1 < parts.Length; i += 2)
                if (pass == 0 ? parts[i] == version : !char.IsDigit(parts[i][0]))
                    return [.. parts[i + 1].Split('\n').Where(l => l.StartsWith("### ", StringComparison.Ordinal) || l.StartsWith("- ", StringComparison.Ordinal))];
        return [];
    }

    [GeneratedRegex(@"^## \[([^\]]+)\].*$", RegexOptions.Multiline)]
    private static partial Regex HeadingPattern();
}
