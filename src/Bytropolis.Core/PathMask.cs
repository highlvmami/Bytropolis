using System.Text.RegularExpressions;

namespace Bytropolis.Core;

/// <summary>Log ve raporlarda yolları ve kullanıcı adını gizler.</summary>
public static partial class PathMask
{
    public static bool Enabled { get; set; } = true;

    /// <summary>Yolun yalnız sürücüsünü ve derinliğini bırakır: <c>C:\…(4)</c>.</summary>
    public static string Path(string? path)
    {
        if (!Enabled || string.IsNullOrEmpty(path)) return path ?? "";
        var parts = path.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        var drive = parts.Length > 0 && parts[0].EndsWith(':') ? parts[0] : "?";
        return $"{drive}\\…({Math.Max(0, parts.Length - 1)})";
    }

    /// <summary>Serbest metindeki yolları ve kullanıcı adını siler.</summary>
    public static string Text(string text)
    {
        text = AnyPath().Replace(text, m => m.Value[..2] + "\\<yol>");
        text = NetworkPath().Replace(text, "\\\\<ağ yolu>");
        var user = Environment.UserName;
        return user.Length > 1 ? text.Replace(user, "<kullanıcı>", StringComparison.OrdinalIgnoreCase) : text;
    }

    // Tırnaklı yolda kapanan tırnağa, tırnaksız yolda satır sonuna kadar siler. Boşluklu adlar sızmasın.
    [GeneratedRegex("""[A-Za-z]:[\\/][^"'<>|\r\n]*""")]
    private static partial Regex AnyPath();

    [GeneratedRegex("""\\\\[^"'<>|\r\n]+""")]
    private static partial Regex NetworkPath();
}
