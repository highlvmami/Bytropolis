using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Bytropolis.Scanning;

/// <summary>
/// Dosyayı son erişim zamanını değiştirmeden okur. Yoksa kopya aramak ya da önizlemek dosyayı yeni kullanılmış gösterir
/// ve terk edilmiş dosyalar listeden düşerdi.
/// </summary>
public static partial class QuietFile
{
    private const uint ReadData = 0x80000000, WriteAttributes = 0x100, Sequential = 0x08000000;

    public static FileStream Open(string path, bool sequential = false)
    {
        var full = LongPath.Extend(path);
        var handle = CreateFile(full, ReadData | WriteAttributes, FileShare.ReadWrite | FileShare.Delete, 0, FileMode.Open, sequential ? Sequential : 0, 0);
        if (!handle.IsInvalid)
        {
            // -1: bu tutamaçla yapılan okumalar son erişimi güncellemesin.
            var never = -1L;
            _ = SetFileTime(handle, 0, in never, 0);
            return new FileStream(handle, FileAccess.Read, 1);
        }
        handle.Dispose();
        // Öznitelik izni olmayan dosya yine de okunabilir.
        return new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, sequential ? FileOptions.SequentialScan : FileOptions.None);
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, FileShare share, nint security, FileMode mode, uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetFileTime(SafeFileHandle file, nint created, in long accessed, nint written);
}
