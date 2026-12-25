using System.Buffers.Binary;
using System.Text;

namespace Bytropolis.Layout;

/// <summary>
/// Şehri sahneye giden ikili pakete yazar. Biçim city-web/src/packet.ts ile aynı olmalıdır.
/// Başlık 32 bayt, mahalle 40 bayt, bina 48 bayt, sonra UTF-8 adlar. Bütün sayılar little-endian.
/// </summary>
public static class CityPacket
{
    public const uint Magic = 0x31545942; // "BYT1"
    public const int HeaderSize = 32, DistrictSize = 40, BuildingSize = 48;

    public static byte[] Write(CityPlan plan)
    {
        var names = new NameTable();
        var body = plan.Districts.Count * DistrictSize + plan.Buildings.Count * BuildingSize;
        var head = new byte[HeaderSize + body];
        var o = HeaderSize;
        foreach (var d in plan.Districts)
        {
            var s = head.AsSpan(o, DistrictSize);
            I32(s, 0, d.Id); I32(s, 4, d.Parent);
            F32(s, 8, d.Rect.X); F32(s, 12, d.Rect.Z); F32(s, 16, d.Rect.W); F32(s, 20, d.Rect.D);
            BinaryPrimitives.WriteUInt16LittleEndian(s[24..], (ushort)d.Flags);
            s[26] = d.Depth;
            F32(s, 28, d.Size / 1048576f); I32(s, 32, d.Count); I32(s, 36, names.Add(d.Name));
            o += DistrictSize;
        }
        foreach (var b in plan.Buildings)
        {
            var s = head.AsSpan(o, BuildingSize);
            I32(s, 0, b.Id);
            F32(s, 4, b.Rect.X); F32(s, 8, b.Rect.Z); F32(s, 12, b.Rect.W); F32(s, 16, b.Rect.D); F32(s, 20, b.Height);
            BinaryPrimitives.WriteUInt16LittleEndian(s[24..], (ushort)b.Flags);
            s[26] = b.Style;
            F32(s, 28, b.Size / 1048576f); I32(s, 32, b.AgeDays); I32(s, 36, b.Count); I32(s, 40, names.Add(b.Name)); I32(s, 44, b.District);
            o += BuildingSize;
        }
        var text = names.ToArray();
        var h = head.AsSpan(0, HeaderSize);
        BinaryPrimitives.WriteUInt32LittleEndian(h, Magic);
        I32(h, 4, plan.Districts.Count); I32(h, 8, plan.Buildings.Count); I32(h, 12, text.Length);
        I32(h, 16, plan.RootId); F32(h, 20, plan.Side);
        var result = new byte[head.Length + text.Length];
        head.CopyTo(result, 0);
        text.CopyTo(result, head.Length);
        return result;
    }

    private static void I32(Span<byte> s, int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(s[at..], v);
    private static void F32(Span<byte> s, int at, float v) => BinaryPrimitives.WriteSingleLittleEndian(s[at..], v);

    private sealed class NameTable
    {
        private readonly MemoryStream _stream = new();
        private readonly Dictionary<string, int> _seen = new(StringComparer.Ordinal);

        public int Add(string name)
        {
            if (_seen.TryGetValue(name, out var at)) return at;
            at = (int)_stream.Length;
            var bytes = Encoding.UTF8.GetBytes(name);
            Span<byte> len = stackalloc byte[2];
            BinaryPrimitives.WriteUInt16LittleEndian(len, (ushort)bytes.Length);
            _stream.Write(len);
            _stream.Write(bytes);
            _seen[name] = at;
            return at;
        }

        public byte[] ToArray() => _stream.ToArray();
    }
}
