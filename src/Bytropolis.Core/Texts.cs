using System.Globalization;

namespace Bytropolis.Core;

/// <summary>TR ve EN metinler. WPF, sahne ve sihirbaz aynı kaynağı kullanır.</summary>
public sealed class Texts
{
    public static readonly string[] Languages = ["tr", "en"];
    private Dictionary<string, string> _map = [];

    public static Texts Current { get; } = new();

    public string Language { get; private set; } = "en";
    public CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en-US");
    public IReadOnlyDictionary<string, string> All => _map;
    public event Action? Changed;

    public Texts() => Use("en");

    /// <param name="language">"tr", "en" veya sistemi izlemek için "system".</param>
    public void Use(string language)
    {
        if (language == "system")
            language = CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "tr" ||
                       CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" ? "tr" : "en";
        if (!Languages.Contains(language)) language = "en";
        _map = Load(language);
        Language = language;
        Culture = CultureInfo.GetCultureInfo(language == "tr" ? "tr-TR" : "en-US");
        Changed?.Invoke();
    }

    public string this[string key] => _map.TryGetValue(key, out var v) ? v : $"[{key}]";

    public string Format(string key, params object[] args) => string.Format(Culture, this[key], args);

    public string Size(long bytes) => ByteSize.Format(bytes, Culture);

    /// <summary>texts.tsv sütunları: anahtar, Türkçe, İngilizce. "\\n" satır sonudur.</summary>
    public static Dictionary<string, string> Load(string language)
    {
        var column = Array.IndexOf(Languages, language) + 1;
        using var s = typeof(Texts).Assembly.GetManifestResourceStream("Bytropolis.Core.Text.texts.tsv")!;
        using var reader = new StreamReader(s);
        var map = new Dictionary<string, string>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var cells = line.Split('\t');
            if (cells.Length != 3) throw new InvalidDataException($"texts.tsv satırı bozuk: {line}");
            map.Add(cells[0], cells[column].Replace("\\n", "\n"));
        }
        return map;
    }
}
