using System.Buffers.Binary;

namespace Bytropolis.Core;

/// <summary>Windows'un Başlat menüsü için tuttuğu "en son ne zaman açıldı" kaydını okur (T3). Yalnız okur, hiçbir yere göndermez.</summary>
public static class UserAssist
{
    /// <summary>Kayıt adları her harfi on üç kaydırarak yazılır.</summary>
    public static string Decode(string name) => string.Create(name.Length, name, (to, from) =>
    {
        for (var i = 0; i < to.Length; i++)
            to[i] = from[i] switch { >= 'a' and <= 'z' => (char)((from[i] - 'a' + 13) % 26 + 'a'), >= 'A' and <= 'Z' => (char)((from[i] - 'A' + 13) % 26 + 'A'), var c => c };
    });

    /// <summary>Son açılış; hiç açılmadıysa null.</summary>
    public static DateTime? LastRun(ReadOnlySpan<byte> value)
    {
        if (value.Length < 68) return null;
        var t = BinaryPrimitives.ReadInt64LittleEndian(value[60..]);
        // 2000 yılından öncesi ve gelecek geçerli bir tarih değildir.
        return t < 125_911_584_000_000_000 || t > DateTime.UtcNow.AddDays(2).ToFileTimeUtc() ? null : DateTime.FromFileTimeUtc(t);
    }

    /// <summary>Programın klasöründeki bir exe ya da adını taşıyan bir kısayol için bilinen en son açılış.</summary>
    /// <param name="runs">Yol (bilinen klasörler açılmış) ve zaman.</param>
    public static DateTime? For(string name, string? folder, IEnumerable<(string Path, DateTime At)> runs)
    {
        DateTime? last = null;
        var home = folder?.TrimEnd('\\') + "\\";
        foreach (var (path, at) in runs)
        {
            if (last >= at) continue;
            var mine = home.Length > 4 && path.StartsWith(home, StringComparison.OrdinalIgnoreCase);
            if (!mine && path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                var link = path[(path.LastIndexOf('\\') + 1)..^4];
                mine = link.Equals(name, StringComparison.OrdinalIgnoreCase) || link.Length >= 4 && name.StartsWith(link + " ", StringComparison.OrdinalIgnoreCase);
            }
            if (mine) last = at;
        }
        return last;
    }
}
