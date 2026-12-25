using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Bytropolis.Core;
using Bytropolis.Core.Model;

namespace Bytropolis.Storage;

/// <summary>Son taramayı diskte saklar, uygulama açılınca şehir beklemeden görünür (T16).</summary>
public sealed class TreeCache(string? folder = null)
{
    private const int Magic = 0x42595443, Format = 1;
    private readonly string _folder = folder ?? AppPaths.Cache;

    private string FileOf(string root) =>
        Path.Combine(_folder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root.TrimEnd('\\').ToUpperInvariant())))[..24] + ".agac");

    public DateTimeOffset? ScannedAt(string root)
    {
        var f = new FileInfo(FileOf(root));
        return f.Exists ? f.LastWriteTimeUtc : null;
    }

    public void Delete(string root) => File.Delete(FileOf(root));

    /// <summary>Çağıran taraf ağaç kilidini tutar.</summary>
    public void Save(DiskTree tree)
    {
        Directory.CreateDirectory(_folder);
        var path = FileOf(tree.RootPath);
        var temp = path + ".yeni";
        using (var w = new BinaryWriter(new BufferedStream(new ZLibStream(File.Create(temp), CompressionLevel.Fastest), 1 << 16)))
        {
            w.Write(Magic);
            w.Write(Format);
            w.Write(tree.RootPath);
            // Önce üst, sonra alt: aynı klasörün kayıtları art arda gelir ve tek seferde eklenir.
            var queue = new Queue<int>();
            queue.Enqueue(DiskTree.Root);
            while (queue.TryDequeue(out var folder))
            {
                var n = 0;
                foreach (var _ in tree.Children(folder)) n++;
                w.Write7BitEncodedInt(n);
                foreach (var c in tree.Children(folder))
                {
                    w.Write(tree.Name(c));
                    w.Write((ushort)tree.Flags(c));
                    w.Write7BitEncodedInt64(tree.Created(c));
                    w.Write7BitEncodedInt64(tree.Modified(c));
                    w.Write7BitEncodedInt64(tree.Accessed(c));
                    w.Write(tree.FileId(c));
                    if (tree.IsDirectory(c)) { queue.Enqueue(c); continue; }
                    w.Write7BitEncodedInt64(tree.Logical(c));
                    w.Write7BitEncodedInt64(tree.Allocated(c));
                }
            }
        }
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Önbellek yoksa, bozuksa veya eski biçimdeyse null.</summary>
    public DiskTree? Load(string root)
    {
        var path = FileOf(root);
        if (!File.Exists(path)) return null;
        try
        {
            using var r = new BinaryReader(new BufferedStream(new ZLibStream(File.OpenRead(path), CompressionMode.Decompress), 1 << 16));
            if (r.ReadInt32() != Magic || r.ReadInt32() != Format) return null;
            var tree = new DiskTree(r.ReadString(), 1 << 16);
            var queue = new Queue<int>();
            queue.Enqueue(DiskTree.Root);
            var entries = new List<DiskEntry>();
            while (queue.TryDequeue(out var folder))
            {
                entries.Clear();
                for (var n = r.Read7BitEncodedInt(); n > 0; n--)
                {
                    var e = new DiskEntry
                    {
                        Name = r.ReadString(), Flags = (NodeFlags)r.ReadUInt16(), Created = r.Read7BitEncodedInt64(),
                        Modified = r.Read7BitEncodedInt64(), Accessed = r.Read7BitEncodedInt64(), FileId = r.ReadUInt64(),
                    };
                    if (!e.IsDirectory) { e.Logical = r.Read7BitEncodedInt64(); e.Allocated = r.Read7BitEncodedInt64(); }
                    entries.Add(e);
                }
                var first = tree.AddChildren(folder, CollectionsMarshal.AsSpan(entries));
                for (var i = 0; i < entries.Count; i++) if (entries[i].IsDirectory) queue.Enqueue(first + i);
            }
            return tree;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException or ArgumentException) { return null; }
    }
}
