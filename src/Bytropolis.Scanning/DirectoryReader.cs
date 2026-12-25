using System.Runtime.InteropServices;
using Bytropolis.Core.Model;

namespace Bytropolis.Scanning;

public enum ReadStatus { Ok, Denied, Missing, Failed }

/// <summary>
/// Bir klasörü tek tutamaçla okur. Dosyaları tek tek açmaz, bu yüzden bulut dosyası inmez.
/// Örnek iş parçacığına özeldir.
/// </summary>
public sealed unsafe class DirectoryReader : IDisposable
{
    private const int BufferSize = 128 * 1024;
    private readonly byte* _buffer = (byte*)NativeMemory.AlignedAlloc(BufferSize, 16);

    static DirectoryReader()
    {
        // Verilmezse Windows bulut yer tutucularını sıradan dosya gibi gösterebilir.
        try { Native.RtlSetProcessPlaceholderCompatibilityMode(2); }
        catch (EntryPointNotFoundException) { }
    }

    public ReadStatus Read(string path, List<DiskEntry> entries, bool cloudFolder = false)
    {
        entries.Clear();
        var flags = Native.BACKUP_SEMANTICS | (cloudFolder ? 0 : Native.OPEN_REPARSE_POINT);
        using var handle = Native.CreateFile(LongPath.Extend(path.EndsWith(':') ? path + "\\" : path),
            Native.FILE_LIST_DIRECTORY, Native.SHARE_ALL, null, Native.OPEN_EXISTING, flags, 0);
        if (handle.IsInvalid) return Status(Marshal.GetLastPInvokeError());

        var info = Native.FileIdBothDirectoryRestartInfo;
        while (Native.GetFileInformationByHandleEx(handle, info, _buffer, BufferSize))
        {
            info = Native.FileIdBothDirectoryInfo;
            for (var p = _buffer; ; p += *(uint*)p)
            {
                Parse(p, path, entries);
                if (*(uint*)p == 0) break;
            }
        }
        var error = Marshal.GetLastPInvokeError();
        return error is Native.ERROR_NO_MORE_FILES or Native.ERROR_FILE_NOT_FOUND ? ReadStatus.Ok : Status(error);
    }

    private static void Parse(byte* p, string folder, List<DiskEntry> entries)
    {
        var length = *(int*)(p + 60) / 2;
        var chars = (char*)(p + 104);
        if (length == 1 && chars[0] == '.' || length == 2 && chars[0] == '.' && chars[1] == '.') return;
        var attr = *(uint*)(p + 56);
        var e = new DiskEntry
        {
            Name = new string(chars, 0, length),
            Created = Time(*(long*)(p + 8)),
            Accessed = Time(*(long*)(p + 16)),
            Modified = Time(*(long*)(p + 24)),
            Logical = *(long*)(p + 40),
            Allocated = *(long*)(p + 48),
            FileId = *(ulong*)(p + 96),
        };
        var tag = (attr & Native.ATTR_REPARSE) != 0 ? *(uint*)(p + 64) : 0;
        e.Flags = FlagsOf(attr, tag);
        // "compact /exe" ile sıkıştırılmış dosyanın klasör kaydında ayrılan alan 0 yazar, özniteliği de sıkışık görünmez.
        var hidden = e.Allocated == 0 && e.Logical > 0;
        if ((hidden || (e.Flags & (NodeFlags.Compressed | NodeFlags.Sparse)) != 0) && (e.Flags & (NodeFlags.Directory | NodeFlags.CloudOnly | NodeFlags.Link)) == 0)
        {
            var low = Native.GetCompressedFileSize(LongPath.Extend(folder + "\\" + e.Name), out var high);
            if (low != uint.MaxValue || Marshal.GetLastPInvokeError() == 0) e.Allocated = (long)((ulong)high << 32 | low);
        }
        entries.Add(e);
    }

    internal static NodeFlags FlagsOf(uint attr, uint tag)
    {
        var f = NodeFlags.None;
        if ((attr & Native.ATTR_DIRECTORY) != 0) f |= NodeFlags.Directory;
        if ((attr & Native.ATTR_HIDDEN) != 0) f |= NodeFlags.Hidden;
        if ((attr & Native.ATTR_SYSTEM) != 0) f |= NodeFlags.System;
        if ((attr & Native.ATTR_COMPRESSED) != 0) f |= NodeFlags.Compressed;
        if ((attr & Native.ATTR_SPARSE) != 0) f |= NodeFlags.Sparse;
        // 0x20000000: "name surrogate". Junction, sembolik bağ ve bağlama noktası başka bir yeri gösterir.
        if ((tag & 0x20000000) != 0) f |= NodeFlags.Link;
        // IO_REPARSE_TAG_CLOUD ailesi: 0x9000x01A.
        if ((tag & 0xFFFF0FFF) == 0x9000001A) f |= NodeFlags.CloudSynced;
        if ((attr & (Native.ATTR_RECALL_ON_DATA_ACCESS | Native.ATTR_RECALL_ON_OPEN)) != 0 ||
            (attr & Native.ATTR_OFFLINE) != 0 && (attr & Native.ATTR_DIRECTORY) == 0) f |= NodeFlags.CloudOnly;
        return f;
    }

    private static long Time(long fileTime) => fileTime <= 0 ? 0 : fileTime + 504911232000000000L;

    private static ReadStatus Status(int error) => error switch
    {
        5 or 32 or 1314 => ReadStatus.Denied,
        2 or 3 or 267 => ReadStatus.Missing,
        _ => ReadStatus.Failed,
    };

    public void Dispose()
    {
        NativeMemory.AlignedFree(_buffer);
        GC.SuppressFinalize(this);
    }

    ~DirectoryReader() => NativeMemory.AlignedFree(_buffer);
}
