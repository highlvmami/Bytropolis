namespace Bytropolis.Core;

/// <summary>Uygulama verisinin yeri. Kurulum klasörünün dışındadır, güncelleme dokunmaz.</summary>
public static class AppPaths
{
    public const string RepositoryUrl = "https://github.com/highlvmami/Bytropolis";

    public static string Data { get; } = Environment.GetEnvironmentVariable("BYTROPOLIS_DATA") is { Length: > 0 } d
        ? System.IO.Path.GetFullPath(d)
        : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BytropolisData");

    public static string Settings => System.IO.Path.Combine(Data, "settings.json");
    public static string Database => System.IO.Path.Combine(Data, "bytropolis.db");
    public static string Logs => System.IO.Path.Combine(Data, "logs");
    public static string Cache => System.IO.Path.Combine(Data, "cache");
    public static string Browser => System.IO.Path.Combine(Data, "webview");
    public static string Guard => System.IO.Path.Combine(Data, "guard");
}
