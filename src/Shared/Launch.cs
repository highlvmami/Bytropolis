#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Bytropolis.Shared;

public static class Launch
{
    public static Process Start(string exe, IEnumerable<string> args, string folder) =>
        Process.Start(new ProcessStartInfo(exe, string.Join(" ", args.Select(Quote))) { UseShellExecute = false, WorkingDirectory = folder })!;

    /// <summary>Windows'un argüman ayırma kuralı: tırnak ve tırnaktan önceki ters bölüler kaçırılır.</summary>
    internal static string Quote(string a)
    {
        if (a.Length > 0 && a.IndexOfAny([' ', '\t', '"']) < 0) return a;
        var b = new System.Text.StringBuilder("\"");
        var slashes = 0;
        foreach (var c in a)
        {
            if (c == '\\') { slashes++; continue; }
            b.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
            slashes = 0;
        }
        return b.Append('\\', slashes * 2).Append('"').ToString();
    }
}
