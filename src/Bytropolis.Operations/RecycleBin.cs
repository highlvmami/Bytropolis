using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Bytropolis.Operations;

/// <summary>Dosyanın gerçekten Geri Dönüşüm Kutusu'na gideceğini önceden denetler (D4). Emin olunamıyorsa izin vermez.</summary>
public static class RecycleBin
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket";

    /// <summary>Uygunsa null, değilse nedeninin metin anahtarı.</summary>
    public static string? Check(string path, long bytes)
    {
        var root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\", StringComparison.Ordinal)) return "bin.drive";
        try { if (new DriveInfo(root).DriveType != DriveType.Fixed) return "bin.drive"; }
        catch (Exception e) when (e is IOException or ArgumentException) { return "bin.drive"; }

        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            using (var p = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer"))
                if (p?.GetValue("NoRecycleFiles") is int and not 0) return "bin.off";

        var name = new StringBuilder(64);
        if (!GetVolumeNameForVolumeMountPoint(root, name, name.Capacity)) return "bin.unknown";
        var volume = name.ToString();
        var open = volume.IndexOf('{');
        if (open < 0) return "bin.unknown";
        using var k = Registry.CurrentUser.OpenSubKey($@"{Key}\Volume\{volume[open..].TrimEnd('\\')}");
        using var all = Registry.CurrentUser.OpenSubKey(Key);
        if (all?.GetValue("UseGlobalSettings") is int and not 0 && all.GetValue("NukeOnDelete") is int and not 0) return "bin.off";
        if (k?.GetValue("NukeOnDelete") is not int nuke || k.GetValue("MaxCapacity") is not int capacity) return "bin.unknown";
        if (nuke != 0) return "bin.off";

        var info = new BinInfo { Size = Marshal.SizeOf<BinInfo>() };
        if (SHQueryRecycleBin(root, ref info) != 0) return "bin.unknown";
        var limit = capacity * 1024L * 1024;
        if (bytes >= limit) return "bin.tooBig";
        // Kutu dolunca Windows en eskileri kalıcı siler; buna biz yol açmayalım.
        return bytes + info.Bytes >= limit ? "bin.full" : null;
    }

    /// <summary>
    /// Geri alınan dosyanın kutuda kalan künyesini ($I…) kaldırır; yoksa Gezgin olmayan bir dosyayı listeler.
    /// Künye gerçekten bu dosyayı anlatmıyorsa ona dokunmaz.
    /// </summary>
    internal static void Forget(string binPath, string original)
    {
        var card = Path.Combine(Path.GetDirectoryName(binPath)!, "$I" + Path.GetFileName(binPath)[2..]);
        try
        {
            if (Path.Exists(binPath) || !File.Exists(card)) return;
            // Biçim 2: sürüm (8), boyut (8), silinme zamanı (8), ad uzunluğu (4), UTF-16 yol
            var b = File.ReadAllBytes(card);
            if (b.Length < 30 || BitConverter.ToInt64(b) != 2) return;
            var length = BitConverter.ToInt32(b, 24);
            if (length is < 2 or > 33000 || 28 + length * 2 > b.Length) return;
            if (Encoding.Unicode.GetString(b, 28, length * 2).TrimEnd('\0').Equals(original, StringComparison.OrdinalIgnoreCase)) File.Delete(card);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BinInfo { public int Size; public long Bytes; public long Items; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string root, ref BinInfo info);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumeNameForVolumeMountPoint(string root, StringBuilder name, int size);
}
