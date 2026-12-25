using System.IO.Compression;
using Bytropolis.Core.Model;
using Microsoft.Data.Sqlite;

namespace Bytropolis.Storage;

/// <param name="Used">O gün sürücüde dolu olan alan.</param>
/// <param name="Bytes">Kaydın veritabanında kapladığı yer.</param>
public sealed record Snapshot(long Id, DateTimeOffset At, long Used, long Total, long Bytes);

/// <summary>
/// Şehrin geçmişi (Z1, Z5). Yalnız klasör toplamları ve büyük dosyaların adı, boyutu ve tarihi saklanır;
/// dosya içeriği okunmaz. Küçükler klasör başına tek toplamda birleşir.
/// </summary>
public sealed class SnapshotStore(Database db)
{
    private const int Format = 1;

    /// <summary>Çağıran taraf ağaç kilidini tutar.</summary>
    public long Save(DiskTree tree, DateTimeOffset at, long used, long total, long minFile)
    {
        // Küçük bir klasör tarandıysa sabit sınır hiçbir dosyayı göstermezdi.
        minFile = Math.Clamp(tree.Allocated(DiskTree.Root) / 2000, 1, Math.Max(1, minFile));
        var data = Pack(tree, minFile);
        using var c = db.Open();
        using var q = c.CreateCommand();
        q.CommandText = "INSERT INTO snapshots (root, at, used, total, bytes, data) VALUES ($r, $a, $u, $t, $b, $d); SELECT last_insert_rowid();";
        q.Parameters.AddWithValue("$r", Key(tree.RootPath));
        q.Parameters.AddWithValue("$a", at.ToUnixTimeMilliseconds());
        q.Parameters.AddWithValue("$u", used);
        q.Parameters.AddWithValue("$t", total);
        q.Parameters.AddWithValue("$b", data.Length);
        q.Parameters.AddWithValue("$d", data);
        return (long)q.ExecuteScalar()!;
    }

    /// <summary>Eskiden yeniye.</summary>
    public IReadOnlyList<Snapshot> List(string root)
    {
        using var c = db.Open();
        return Read(c, "WHERE root = $r ORDER BY at, id", ("$r", Key(root))).ConvertAll(s => s.Shot);
    }

    public DiskTree? Load(long id)
    {
        using var c = db.Open();
        using var q = c.CreateCommand();
        q.CommandText = "SELECT root, data FROM snapshots WHERE id = $i";
        q.Parameters.AddWithValue("$i", id);
        using var r = q.ExecuteReader();
        if (!r.Read()) return null;
        try { return Unpack((byte[])r[1]); }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException or ArgumentException) { return null; }
    }

    /// <summary>
    /// Bugünün hepsi, son 30 günün günde biri, sonraki altı ayın haftada biri, daha eskinin ayda biri kalır.
    /// Toplam yine sınırı aşarsa en eskiden silinir; her şehrin en yeni kaydı kalır.
    /// </summary>
    public void Thin(DateTimeOffset now, long limitBytes)
    {
        using var c = db.Open();
        var all = Read(c, "ORDER BY at DESC, id DESC");
        var kept = new List<(string Root, Snapshot Shot)>();
        var drop = new List<long>();
        var seen = new HashSet<(string, char, int)>();
        foreach (var s in all)
        {
            var day = DateOnly.FromDateTime(s.Shot.At.ToLocalTime().DateTime);
            var age = DateOnly.FromDateTime(now.ToLocalTime().DateTime).DayNumber - day.DayNumber;
            var slot = age <= 0 ? ('b', (int)s.Shot.Id) : age <= 30 ? ('g', day.DayNumber) : age <= 212 ? ('h', day.DayNumber / 7) : ('a', day.Year * 12 + day.Month);
            if (seen.Add((s.Root, slot.Item1, slot.Item2))) kept.Add(s); else drop.Add(s.Shot.Id);
        }
        var size = kept.Sum(k => k.Shot.Bytes);
        var newest = kept.GroupBy(k => k.Root).Select(g => g.First().Shot.Id).ToHashSet();
        for (var i = kept.Count - 1; i >= 0 && size > limitBytes; i--)
        {
            if (newest.Contains(kept[i].Shot.Id)) continue;
            drop.Add(kept[i].Shot.Id);
            size -= kept[i].Shot.Bytes;
        }
        if (drop.Count == 0) return;
        using (var t = c.BeginTransaction())
        {
            foreach (var id in drop) Database.Run(c, t, "DELETE FROM snapshots WHERE id = $i", ("$i", id));
            t.Commit();
        }
        Database.Run(c, null, "VACUUM");
    }

    public long TotalBytes()
    {
        using var c = db.Open();
        return Convert.ToInt64(Database.Scalar(c, "SELECT COALESCE(SUM(bytes), 0) FROM snapshots"));
    }

    public void Clear()
    {
        using var c = db.Open();
        Database.Run(c, null, "DELETE FROM snapshots");
        Database.Run(c, null, "VACUUM");
    }

    private static string Key(string root) => root.TrimEnd('\\').ToUpperInvariant();

    private static List<(string Root, Snapshot Shot)> Read(SqliteConnection c, string rest, params (string, object)[] values)
    {
        using var q = c.CreateCommand();
        q.CommandText = "SELECT id, root, at, used, total, bytes FROM snapshots " + rest;
        foreach (var (k, v) in values) q.Parameters.AddWithValue(k, v);
        using var r = q.ExecuteReader();
        var list = new List<(string, Snapshot)>();
        while (r.Read()) list.Add((r.GetString(1), new(r.GetInt64(0), DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(2)), r.GetInt64(3), r.GetInt64(4), r.GetInt64(5))));
        return list;
    }

    internal static byte[] Pack(DiskTree tree, long minFile)
    {
        // Çok küçük klasörler de üst klasörün toplamına katılır; yoksa kaydın çoğunu onlar doldururdu.
        var minFolder = Math.Max(1, minFile / 10);
        var buffer = new MemoryStream();
        using (var w = new BinaryWriter(new BufferedStream(new ZLibStream(buffer, CompressionLevel.Optimal), 1 << 16)))
        {
            w.Write(Format);
            w.Write(tree.RootPath);
            var queue = new Queue<int>();
            queue.Enqueue(DiskTree.Root);
            var own = new List<int>();
            while (queue.TryDequeue(out var folder))
            {
                own.Clear();
                long logical = 0, allocated = 0;
                var files = 0;
                foreach (var c in tree.Children(folder))
                {
                    if (!tree.Has(c, NodeFlags.Rest) && tree.Allocated(c) >= (tree.IsDirectory(c) ? minFolder : minFile)) { own.Add(c); continue; }
                    logical += tree.Logical(c);
                    allocated += tree.Allocated(c);
                    files += tree.FileCount(c);
                }
                w.Write7BitEncodedInt64(logical);
                w.Write7BitEncodedInt64(allocated);
                w.Write7BitEncodedInt(files);
                w.Write7BitEncodedInt(own.Count);
                foreach (var c in own)
                {
                    w.Write(tree.Name(c));
                    w.Write((ushort)tree.Flags(c));
                    w.Write7BitEncodedInt64(tree.LastUsed(c));
                    if (tree.IsDirectory(c)) { queue.Enqueue(c); continue; }
                    w.Write7BitEncodedInt64(tree.Logical(c));
                    w.Write7BitEncodedInt64(tree.Allocated(c));
                }
            }
        }
        return buffer.ToArray();
    }

    internal static DiskTree? Unpack(byte[] data)
    {
        using var r = new BinaryReader(new BufferedStream(new ZLibStream(new MemoryStream(data), CompressionMode.Decompress), 1 << 16));
        if (r.ReadInt32() != Format) return null;
        var tree = new DiskTree(r.ReadString(), 4096);
        var queue = new Queue<int>();
        queue.Enqueue(DiskTree.Root);
        while (queue.TryDequeue(out var folder))
        {
            var (logical, allocated, files) = (r.Read7BitEncodedInt64(), r.Read7BitEncodedInt64(), r.Read7BitEncodedInt());
            if (files > 0) tree.AddRest(folder, logical, allocated, files);
            for (var n = r.Read7BitEncodedInt(); n > 0; n--)
            {
                var e = new DiskEntry { Name = r.ReadString(), Flags = (NodeFlags)r.ReadUInt16(), Modified = r.Read7BitEncodedInt64() };
                if (!e.IsDirectory) { e.Logical = r.Read7BitEncodedInt64(); e.Allocated = r.Read7BitEncodedInt64(); }
                var id = tree.Add(folder, e);
                if (e.IsDirectory) queue.Enqueue(id);
            }
        }
        return tree;
    }
}
