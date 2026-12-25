using System.Globalization;

namespace Bytropolis.Core;

public static class ByteSize
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB"];

    /// <summary>Windows gibi 1024 tabanıyla yazar, sayılar Gezgin ile aynı görünsün.</summary>
    public static string Format(long bytes, CultureInfo culture)
    {
        double v = Math.Abs(bytes);
        var u = 0;
        while (v >= 1024 && u < Units.Length - 1) { v /= 1024; u++; }
        var text = v.ToString(u == 0 || v >= 100 ? "0" : v >= 10 ? "0.#" : "0.##", culture);
        return $"{(bytes < 0 ? "-" : "")}{text} {Units[u]}";
    }
}
