using System.Runtime.InteropServices;
using Bytropolis.Scanning;
using Microsoft.Win32.SafeHandles;

namespace Bytropolis.Operations;

internal static unsafe partial class RealPath
{
    /// <summary>
    /// Üst klasörü bağları izleyerek açar ve gerçek yerini sorar, sonra kaydın diskteki gerçek adını ekler.
    /// Kaydın kendisi bağsa izlenmez. Çözülemezse null.
    /// </summary>
    public static string? Resolve(string path)
    {
        var parent = Path.GetDirectoryName(path);
        if (parent is null) return null;
        var folder = Final(parent, follow: true);
        if (folder is null) return null;
        // Kısa adı (PROGRA~1) uzun ada çevirmek için kaydın kendisine de bakılır.
        var self = Final(path, follow: false);
        return self is null ? null : folder.TrimEnd('\\') + "\\" + Path.GetFileName(self);
    }

    /// <summary>Klasörün bağlar izlenince vardığı yer; yoksa null.</summary>
    public static string? Target(string path) => path.Length == 0 ? null : Final(path, follow: true);

    private static string? Final(string path, bool follow)
    {
        using var h = CreateFile(LongPath.Extend(path), 0, 7, null, 3, 0x02000000u | (follow ? 0 : 0x00200000u | 0x00100000u), 0);
        if (h.IsInvalid) return null;
        var buffer = new char[1024];
        while (true)
        {
            var n = GetFinalPathNameByHandle(h, buffer, (uint)buffer.Length, 0);
            if (n == 0) return null;
            if (n < buffer.Length) return LongPath.Strip(new string(buffer, 0, (int)n));
            buffer = new char[n + 1];
        }
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, void* security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetFinalPathNameByHandle(SafeFileHandle handle, [Out] char[] path, uint size, uint flags);
}
