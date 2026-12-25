namespace Bytropolis.Core.Model;

/// <summary>Bir klasör okunurken bulunan tek kayıt. Zamanlar UTC tick.</summary>
public struct DiskEntry
{
    public string Name;
    public NodeFlags Flags;
    public long Logical;
    public long Allocated;
    public long Created;
    public long Modified;
    public long Accessed;
    public ulong FileId;

    public readonly bool IsDirectory => (Flags & NodeFlags.Directory) != 0;
}
