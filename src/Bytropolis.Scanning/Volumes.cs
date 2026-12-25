namespace Bytropolis.Scanning;

public sealed record VolumeInfo(string Root, string Label, string FileSystem, DriveType Type, long Total, long Free, bool? SeekPenalty)
{
    public long Used => Total - Free;
    public bool TracksFileIds => FileSystem is "NTFS" or "ReFS";
}

public static unsafe class Volumes
{
    public static IReadOnlyList<VolumeInfo> List()
    {
        var result = new List<VolumeInfo>();
        foreach (var d in DriveInfo.GetDrives())
            if (Read(d) is { } v) result.Add(v);
        return result;
    }

    public static VolumeInfo? For(string path)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(path));
        if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\", StringComparison.Ordinal)) return null;
        return Read(new DriveInfo(root));
    }

    private static VolumeInfo? Read(DriveInfo d)
    {
        try
        {
            if (!d.IsReady) return null;
            return new(d.Name, d.VolumeLabel, d.DriveFormat, d.DriveType, d.TotalSize, d.TotalFreeSpace,
                d.DriveType is DriveType.Fixed or DriveType.Removable ? HasSeekPenalty(d.Name[0]) : null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Dönen disk mi? Yönetici izni gerektirmez. Bilinemezse null.</summary>
    private static bool? HasSeekPenalty(char letter)
    {
        using var h = Native.CreateFile($@"\\.\{letter}:", 0, Native.SHARE_ALL, null, Native.OPEN_EXISTING, 0, 0);
        if (h.IsInvalid) return null;
        // STORAGE_PROPERTY_QUERY { StorageDeviceSeekPenaltyProperty = 7, PropertyStandardQuery = 0 }
        var query = stackalloc uint[3] { 7, 0, 0 };
        var result = stackalloc uint[3];
        return Native.DeviceIoControl(h, 0x2D1400, query, 12, result, 12, out var got, 0) && got >= 9
            ? (result[2] & 0xFF) != 0 : null;
    }
}
