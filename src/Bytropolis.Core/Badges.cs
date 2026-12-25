namespace Bytropolis.Core;

/// <summary>Rozetler (E4). Süre sınırı ve ceza yoktur.</summary>
public static class Badges
{
    public const long RenewalBytes = 10L * 1024 * 1024 * 1024;
    public static readonly IReadOnlyList<string> All = ["first", "renewal", "twins", "mayor"];

    /// <param name="history">Aynı şehrin ilk ve son taraması arasındaki süre.</param>
    public static IEnumerable<string> For(long cleanedBytes, bool cleanedAny, bool cleanedTwin, TimeSpan history)
    {
        if (cleanedAny) yield return "first";
        if (cleanedBytes >= RenewalBytes) yield return "renewal";
        if (cleanedTwin) yield return "twins";
        if (history >= TimeSpan.FromDays(30)) yield return "mayor";
    }
}
