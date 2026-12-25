#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Bytropolis.Shared;

/// <summary>Kurulu kopyanın dizin düzeni ve Velopack'in Update.exe aracı.</summary>
public sealed class Install(string root)
{
    public const string AppExe = "Bytropolis.App.exe";
    public string Root { get; } = root.TrimEnd('\\');
    public string Current => Path.Combine(Root, "current");
    public string App => Path.Combine(Current, AppExe);
    public string Update => Path.Combine(Root, "Update.exe");
    public string Packages => Path.Combine(Root, "packages");
    public bool Exists => File.Exists(Update);

    /// <summary>Kurulu sürüm; okunamazsa null.</summary>
    public string? Version
    {
        get
        {
            try
            {
                var m = Regex.Match(File.ReadAllText(Path.Combine(Current, "sq.version")), "<version>([^<]+)</version>");
                return m.Success ? m.Groups[1].Value.Trim() : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
    }

    /// <summary>Bu kurulumdan çalışan uygulama süreçleri.</summary>
    public List<Process> Running()
    {
        var list = new List<Process>();
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(AppExe)))
        {
            string? path = null;
            try { path = p.MainModule?.FileName; }
            catch (System.ComponentModel.Win32Exception) { }
            catch (InvalidOperationException) { }
            if (path is not null && path.StartsWith(Current + "\\", StringComparison.OrdinalIgnoreCase)) list.Add(p); else p.Dispose();
        }
        return list;
    }

    /// <summary>Paketi kurar. Sonuç, gerçekten beklenen sürümün kurulu olmasıdır; yalnız çıkış koduna güvenilmez.</summary>
    public bool Apply(string package, string expected)
    {
        using var p = Process.Start(new ProcessStartInfo(Update, "--silent apply --norestart --package \"" + package + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Root })!;
        return p.WaitForExit(10 * 60_000) && Version == expected;
    }

    public static string Sha256(string file)
    {
        using var s = File.OpenRead(file);
        using var h = SHA256.Create();
        return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "");
    }
}
