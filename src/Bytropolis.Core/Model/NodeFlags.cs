namespace Bytropolis.Core.Model;

[Flags]
public enum NodeFlags : ushort
{
    None = 0,
    Directory = 1,
    /// <summary>Junction, sembolik bağ veya bağlama noktası. İçine girilmez.</summary>
    Link = 2,
    /// <summary>İçeriği yalnız bulutta. Asla okunmaz.</summary>
    CloudOnly = 4,
    /// <summary>Aynı dosyaya başka bir ad. Boyutu bir kez sayılır.</summary>
    HardLinkExtra = 8,
    AccessDenied = 16,
    Compressed = 32,
    Sparse = 64,
    System = 128,
    Hidden = 256,
    /// <summary>Ağaçtan çıkarıldı. Kimlik yeniden kullanılmaz.</summary>
    Removed = 512,
    Excluded = 1024,
    /// <summary>Bulutla eşitlenen bir klasörün parçası (yerelde de var).</summary>
    CloudSynced = 2048,
    /// <summary>Anlık görüntüde tek tek saklanmayan küçük dosyaların toplamı.</summary>
    Rest = 4096,
}

public enum FileCategory : byte
{
    Unknown = 0,
    Video = 1,
    Image = 2,
    Audio = 3,
    Document = 4,
    Code = 5,
    Archive = 6,
    Program = 7,
    Game = 8,
    DiskImage = 9,
}
