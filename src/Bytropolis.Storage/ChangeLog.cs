using Microsoft.Data.Sqlite;

namespace Bytropolis.Storage;

public enum ChangeKind { Recycle, Move, Restore }

/// <param name="Outcome">-1: işlem başladı, sonucu yazılamadan uygulama kapandı.</param>
public sealed record ChangeRow(long Id, long Batch, DateTimeOffset At, ChangeKind Kind, string Path, bool Folder, long Bytes, int Files, int Outcome, string? Reason, string? Bin, string? Target);

/// <summary>İşlem geçmişi (D8). Yalnız bu bilgisayarda durur, kullanıcı silebilir.</summary>
public sealed class ChangeLog(Database db)
{
    public const int Unfinished = -1;

    public long NextBatch()
    {
        using var c = db.Open();
        return Convert.ToInt64(Database.Scalar(c, "SELECT COALESCE(MAX(batch), 0) + 1 FROM changes"));
    }

    /// <summary>İşlemden önce yazılır; uygulama yarıda kapansa bile neye başlandığı bilinir.</summary>
    public long Begin(long batch, ChangeKind kind, string path, bool folder, long bytes, int files, string? target = null)
    {
        using var c = db.Open();
        Database.Run(c, null, "INSERT INTO changes (batch, at, kind, path, folder, bytes, files, outcome, target) VALUES ($b, $at, $k, $p, $f, $y, $n, -1, $t)",
            ("$b", batch), ("$at", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()), ("$k", (int)kind), ("$p", path), ("$f", folder ? 1 : 0), ("$y", bytes), ("$n", files), ("$t", target));
        return Convert.ToInt64(Database.Scalar(c, "SELECT last_insert_rowid()"));
    }

    public void End(long id, int outcome, string? reason, string? bin, string? target)
    {
        using var c = db.Open();
        Database.Run(c, null, "UPDATE changes SET outcome = $o, reason = $r, bin = $b, target = COALESCE($t, target) WHERE id = $id", ("$o", outcome), ("$r", reason), ("$b", bin), ("$t", target), ("$id", id));
    }

    /// <summary>Geri alınan kaydın kutuda karşılığı kalmaz.</summary>
    public void Restored(long id)
    {
        using var c = db.Open();
        Database.Run(c, null, "UPDATE changes SET bin = NULL, kind = 2 WHERE id = $id", ("$id", id));
    }

    public IReadOnlyList<ChangeRow> Read(long? batch = null, int limit = 5000)
    {
        using var c = db.Open();
        using var q = c.CreateCommand();
        q.CommandText = "SELECT id, batch, at, kind, path, folder, bytes, files, outcome, reason, bin, target FROM changes WHERE $b IS NULL OR batch = $b ORDER BY id DESC LIMIT $n";
        q.Parameters.AddWithValue("$b", (object?)batch ?? DBNull.Value);
        q.Parameters.AddWithValue("$n", limit);
        using var r = q.ExecuteReader();
        var rows = new List<ChangeRow>();
        while (r.Read())
            rows.Add(new(r.GetInt64(0), r.GetInt64(1), DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(2)), (ChangeKind)r.GetInt32(3), r.GetString(4), r.GetInt32(5) != 0,
                r.GetInt64(6), r.GetInt32(7), r.GetInt32(8), Text(r, 9), Text(r, 10), Text(r, 11)));
        return rows;
    }

    public void Clear()
    {
        using var c = db.Open();
        Database.Run(c, null, "DELETE FROM changes");
        Database.Run(c, null, "VACUUM");
    }

    private static string? Text(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
}
