using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Bytropolis.Scanning;

internal static unsafe partial class Native
{
    public const uint FILE_LIST_DIRECTORY = 1, FILE_READ_ATTRIBUTES = 0x80;
    public const uint SHARE_ALL = 7;
    public const uint OPEN_EXISTING = 3;
    public const uint BACKUP_SEMANTICS = 0x02000000, OPEN_REPARSE_POINT = 0x00200000, OPEN_NO_RECALL = 0x00100000;
    public const int FileIdBothDirectoryInfo = 10, FileIdBothDirectoryRestartInfo = 11;
    public const int ERROR_NO_MORE_FILES = 18, ERROR_FILE_NOT_FOUND = 2, ERROR_PATH_NOT_FOUND = 3;

    public const uint ATTR_HIDDEN = 0x2, ATTR_SYSTEM = 0x4, ATTR_DIRECTORY = 0x10, ATTR_SPARSE = 0x200, ATTR_REPARSE = 0x400,
        ATTR_COMPRESSED = 0x800, ATTR_OFFLINE = 0x1000, ATTR_RECALL_ON_OPEN = 0x40000, ATTR_RECALL_ON_DATA_ACCESS = 0x400000;

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial SafeFileHandle CreateFile(string name, uint access, uint share, void* security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, void* buffer, uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetFileInformationByHandle(SafeFileHandle handle, out ByHandleInfo info);

    [LibraryImport("kernel32.dll", EntryPoint = "GetCompressedFileSizeW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint GetCompressedFileSize(string name, out uint high);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeviceIoControl(SafeFileHandle handle, uint code, void* input, uint inputSize, void* output, uint outputSize, out uint returned, nint overlapped);

    /// <summary>Bulut yer tutucularını gizlemesin diye süreç başında 2 (EXPOSE) verilir.</summary>
    [LibraryImport("ntdll.dll")]
    public static partial sbyte RtlSetProcessPlaceholderCompatibilityMode(sbyte mode);

    // Win32'de zamanlar iki DWORD'dür, bu yüzden 4 bayt hizalıdır.
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct ByHandleInfo
    {
        public uint Attributes;
        public long Created, Accessed, Modified;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }
}
