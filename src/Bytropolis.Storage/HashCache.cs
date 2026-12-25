using Microsoft.Data.Sqlite;

namespace Bytropolis.Storage;

/// <summary>Dosya özetleri. Yazmalar biriktirilip tek işlemde kaydedilir.</summary>
public sealed class HashCache(Database db)
{
    private readonly Dictionary<(uint, ulong), (long Size, long Modified, byte[]? Partial, byte[]? Full)> _new = [];
    private SqliteConnection? _read;

    public (byte[]? Partial, byte[]? Full) Get(uint volume, ulong fileId, long size, long modified)
    {
        if (_new.TryGetValue((volume, fileId), out var n)) return n.Size == size && n.Modified == modified ? (n.Partial, n.Full) : default;
        _read ??= db.Open();
        using var q = _read.CreateCommand();
        q.CommandText = "SELECT partial, full FROM hashes WHERE volume = $v AND file = $f AND size = $s AND modified = $m";
        q.Parameters.AddWithValue("$v", (long)volume);
        q.Parameters.AddWithValue("$f", unchecked((long)fileId));
        q.Parameters.AddWithValue("$s", size);
        q.Parameters.AddWithValue("$m", modified);
        using var r = q.ExecuteReader();
        return r.Read() ? (r.IsDBNull(0) ? null : (byte[])r[0], r.IsDBNull(1) ? null : (byte[])r[1]) : default;
    }

    public void Put(uint volume, ulong fileId, long size, long modified, byte[]? partial, byte[]? full)
    {
        _new[(volume, fileId)] = (size, modified, partial, full);
        if (_new.Count >= 2000) Save();
    }

    public void Flush()
    {
        Save();
        _read?.Dispose();
        _read = null;
    }

    private void Save()
    {
        if (_new.Count == 0) return;
        using var c = db.Open();
        using var t = c.BeginTransaction();
        foreach (var ((v, f), n) in _new)
            Database.Run(c, t, "INSERT OR REPLACE INTO hashes (volume, file, size, modified, partial, full) VALUES ($v, $f, $s, $m, $p, $h)",
                ("$v", (long)v), ("$f", unchecked((long)f)), ("$s", n.Size), ("$m", n.Modified), ("$p", n.Partial), ("$h", n.Full));
        t.Commit();
        _new.Clear();
    }
}
