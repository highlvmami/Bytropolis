using Bytropolis.Core.Model;

namespace Bytropolis.Scanning;

public readonly record struct FileIdentity(ulong FileId, uint Volume, uint Links, long Size, long ModifiedUtcTicks, NodeFlags Flags);

/// <summary>Tek dosyanın kimliğine bakar. İçerik okumaz, buluttan indirme başlatmaz.</summary>
public static unsafe class FileProbe
{
    public static FileIdentity? Identify(string path)
    {
        using var h = Native.CreateFile(LongPath.Extend(path), Native.FILE_READ_ATTRIBUTES, Native.SHARE_ALL, null,
            Native.OPEN_EXISTING, Native.BACKUP_SEMANTICS | Native.OPEN_REPARSE_POINT | Native.OPEN_NO_RECALL, 0);
        if (h.IsInvalid || !Native.GetFileInformationByHandle(h, out var i)) return null;
        uint tag = 0;
        if ((i.Attributes & Native.ATTR_REPARSE) != 0)
        {
            var info = stackalloc uint[2];
            if (Native.GetFileInformationByHandleEx(h, 9, info, 8)) tag = info[1];
        }
        return new((ulong)i.IndexHigh << 32 | i.IndexLow, i.Volume, i.Links, (long)((ulong)i.SizeHigh << 32 | i.SizeLow),
            i.Modified + 504911232000000000L, DirectoryReader.FlagsOf(i.Attributes, tag));
    }

    /// <summary>Tek kaydı klasör listesindekiyle aynı biçimde okur. Canlı izleme kullanır.</summary>
    public static DiskEntry? ReadEntry(string path)
    {
        var id = Identify(path);
        if (id is not { } i) return null;
        var info = new FileInfo(LongPath.Extend(path));
        var e = new DiskEntry
        {
            Name = Path.GetFileName(path), Flags = i.Flags, FileId = i.FileId, Logical = i.Size, Modified = i.ModifiedUtcTicks,
        };
        try
        {
            e.Created = info.CreationTimeUtc.Ticks;
            e.Accessed = info.LastAccessTimeUtc.Ticks;
        }
        catch (IOException) { return null; }
        if ((i.Flags & (NodeFlags.Directory | NodeFlags.CloudOnly)) == 0)
        {
            var low = Native.GetCompressedFileSize(LongPath.Extend(path), out var high);
            var size = (long)((ulong)high << 32 | low);
            e.Allocated = (i.Flags & (NodeFlags.Compressed | NodeFlags.Sparse)) != 0 ? size : (size + 4095) / 4096 * 4096;
        }
        return e;
    }
}
