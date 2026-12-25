using System.Diagnostics;

namespace Bytropolis.Tests;

/// <summary>
/// Testin kendi klasörü. Bütün yazma ve silme denemeleri yalnız bunun içinde yapılır;
/// <see cref="Guard"/> dışarı çıkan yolu görürse testi patlatır.
/// </summary>
public sealed class TempFolder : IDisposable
{
    public TempFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bytropolis-test", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    private readonly List<string> _junctions = [];
    public string Path { get; }

    public string Guard(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        if (!full.StartsWith(Path + "\\", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Test kendi klasörünün dışına çıkmaya çalıştı.");
        return full;
    }

    public string Dir(string relative) => Directory.CreateDirectory(Guard(System.IO.Path.Combine(Path, relative))).FullName;

    public string File(string relative, int size = 1000, byte fill = 1)
    {
        var bytes = new byte[size];
        Array.Fill(bytes, fill);
        return File(relative, bytes);
    }

    public string File(string relative, byte[] content)
    {
        var p = Guard(System.IO.Path.Combine(Path, relative));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p)!);
        System.IO.File.WriteAllBytes(@"\\?\" + p, content);
        return p;
    }

    /// <summary>mklink ile bağ kurar: /J junction, /H hard link. İkisi de yönetici izni istemez.</summary>
    public void Link(string kind, string relative, string target)
    {
        var p = Process.Start(new ProcessStartInfo("cmd", $"/c mklink {kind} \"{Guard(System.IO.Path.Combine(Path, relative))}\" \"{target}\"")
        { CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
        if (kind == "/J") _junctions.Add(Guard(System.IO.Path.Combine(Path, relative)));
    }

    public void Dispose()
    {
        foreach (var j in _junctions.Where(Directory.Exists)) Directory.Delete(j); // yalnız bağı kaldırır, hedefe dokunmaz
        for (var i = 0; ; i++)
        {
            try { Directory.Delete(@"\\?\" + Path, recursive: true); return; }
            catch (IOException) when (i < 5) { Thread.Sleep(100); }
        }
    }
}
