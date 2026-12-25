using System.Text;

namespace Bytropolis.Scanning;

/// <summary>Metin dosyasının başı (K1). Metin olmayan içerik için null.</summary>
public static class TextPeek
{
    private const int Bytes = 4096, Letters = 900;
    private static readonly HashSet<string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".log", ".csv", ".tsv", ".json", ".xml", ".yml", ".yaml", ".ini", ".toml", ".cfg", ".srt", ".html", ".css", ".js", ".ts", ".jsx", ".tsx", ".cs", ".py",
        ".java", ".kt", ".cpp", ".c", ".h", ".hpp", ".go", ".rs", ".rb", ".php", ".sql", ".sh", ".ps1", ".bat", ".cmd", ".lua", ".swift", ".dart", ".vue", ".tex",
    };

    public static bool Knows(string path) => Known.Contains(Path.GetExtension(path));

    public static string? Read(string path)
    {
        if (!Knows(path)) return null;
        var buffer = new byte[Bytes];
        int n;
        using (var s = QuietFile.Open(path)) n = s.ReadAtLeast(buffer, Bytes, throwOnEndOfStream: false);
        if (n == 0) return null;
        using var reader = new StreamReader(new MemoryStream(buffer, 0, n), new UTF8Encoding(false, false), detectEncodingFromByteOrderMarks: true);
        var text = reader.ReadToEnd();
        if (text.Contains('\0')) return null;
        return text.Length > Letters ? text[..Letters] + "…" : text;
    }
}
