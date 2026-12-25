using System.Runtime.InteropServices;
using System.Text;

namespace Bytropolis.Core.Model;

/// <summary>
/// Düğüm adları. Tarama sürerken dizge tutar; <see cref="Pack"/> sonrası bütün adlar tek bayt dizisindedir ve aynı ad bir kez yazılır.
/// Windows eşi eksik vekil karaktere izin verdiği için UTF-8 kullanılmaz: ad ya Latin-1 ya da ham UTF-16 olarak, kayıpsız saklanır.
/// </summary>
internal sealed class NameTable(int capacity)
{
    /// <summary>Sıfır ve üstü: <see cref="_pool"/> içindeki yer. Eksi: <see cref="_loose"/> sırasının tümleyeni. Sıfırıncı yer boş addır.</summary>
    private int[] _at = new int[capacity];
    private byte[] _pool = [0];
    private readonly List<string> _loose = [];

    public int Capacity => _at.Length;
    /// <summary>Sıkışmış adların toplam baytı.</summary>
    public int PackedBytes => _pool.Length;

    public string this[int id]
    {
        get
        {
            var at = _at[id];
            if (at < 0) return _loose[~at];
            var bytes = Packed(at, out var wide);
            return wide ? new string(MemoryMarshal.Cast<byte, char>(bytes)) : Encoding.Latin1.GetString(bytes);
        }
        set
        {
            if (_at[id] < 0) { _loose[~_at[id]] = value; return; }
            if (_loose.Count == _loose.Capacity) _loose.Capacity += Math.Max(256, _loose.Count < 65_536 ? _loose.Count : _loose.Count / 8);
            _loose.Add(value);
            _at[id] = ~(_loose.Count - 1);
        }
    }

    public bool Same(int id, ReadOnlySpan<char> name)
    {
        if (_at[id] < 0) return name.Equals(_loose[~_at[id]], StringComparison.OrdinalIgnoreCase);
        var bytes = Packed(_at[id], out var wide);
        if ((wide ? bytes.Length / 2 : bytes.Length) != name.Length) return false;
        return Read(bytes, wide, stackalloc char[256]).Equals(name, StringComparison.OrdinalIgnoreCase);
    }

    public bool Contains(int id, ReadOnlySpan<char> text)
    {
        if (_at[id] < 0) return _loose[~_at[id]].AsSpan().Contains(text, StringComparison.OrdinalIgnoreCase);
        var bytes = Packed(_at[id], out var wide);
        return Read(bytes, wide, stackalloc char[256]).Contains(text, StringComparison.OrdinalIgnoreCase);
    }

    public void Resize(int size) => Array.Resize(ref _at, size);

    public void Pack(int count)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal) { [""] = 0 };
        var pool = new List<byte>(Math.Max(256, _pool.Length)) { 0 };
        for (var i = 0; i < count; i++)
        {
            var name = this[i];
            if (!seen.TryGetValue(name, out var at)) { seen[name] = at = pool.Count; Append(pool, name); }
            _at[i] = at;
        }
        _pool = [.. pool];
        _loose.Clear();
        _loose.TrimExcess();
    }

    private static void Append(List<byte> pool, string name)
    {
        var wide = name.AsSpan().ContainsAnyExceptInRange('\0', 'ÿ');
        for (var n = (uint)name.Length << 1 | (wide ? 1u : 0u); ; n >>= 7)
        {
            if (n < 128) { pool.Add((byte)n); break; }
            pool.Add((byte)(n | 128));
        }
        if (wide) pool.AddRange(MemoryMarshal.AsBytes(name.AsSpan()));
        else foreach (var c in name) pool.Add((byte)c);
    }

    private ReadOnlySpan<byte> Packed(int at, out bool wide)
    {
        var n = 0;
        for (var shift = 0; ; shift += 7)
        {
            var b = _pool[at++];
            n |= (b & 127) << shift;
            if (b < 128) break;
        }
        wide = (n & 1) != 0;
        return _pool.AsSpan(at, wide ? n & ~1 : n >> 1);
    }

    private static ReadOnlySpan<char> Read(ReadOnlySpan<byte> bytes, bool wide, Span<char> room)
    {
        if (wide) return MemoryMarshal.Cast<byte, char>(bytes);
        if (bytes.Length > room.Length) room = new char[bytes.Length];
        return room[..Encoding.Latin1.GetChars(bytes, room)];
    }
}
