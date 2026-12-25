namespace Bytropolis.Layout;

/// <summary>
/// Mahallelerin iç düzenini hatırlar (S3). Dosya boyutu değişince satırlar ve sıralar aynı kalır,
/// yalnız oranlar değişir. Böylece şehir yerinde durur.
/// </summary>
public sealed class PlanMemory
{
    internal sealed record Row(List<string> Keys, bool Horizontal);

    internal Dictionary<string, List<Row>> Folders { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal Dictionary<string, float> Sides { get; } = new(StringComparer.OrdinalIgnoreCase);

    public void Clear()
    {
        Folders.Clear();
        Sides.Clear();
    }
}
