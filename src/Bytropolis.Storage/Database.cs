using Bytropolis.Core;
using Microsoft.Data.Sqlite;

namespace Bytropolis.Storage;

/// <summary>
/// Yerel veritabanı. Şema sürümlüdür; her geçiş kendi işlemi içinde yapılır, yarıda kalan geçiş hiç yapılmamış sayılır (G11).
/// </summary>
public sealed class Database
{
    /// <summary>Sırası ve içeriği yayımlandıktan sonra değişmez; yeni şema sona eklenir.</summary>
    private static readonly string[] Migrations =
    [
        """
        CREATE TABLE changes (
            id INTEGER PRIMARY KEY, batch INTEGER NOT NULL, at INTEGER NOT NULL, kind INTEGER NOT NULL, path TEXT NOT NULL, folder INTEGER NOT NULL,
            bytes INTEGER NOT NULL, files INTEGER NOT NULL, outcome INTEGER NOT NULL, reason TEXT, bin TEXT, target TEXT);
        CREATE INDEX changes_batch ON changes (batch);
        """,
        "CREATE TABLE hashes (volume INTEGER NOT NULL, file INTEGER NOT NULL, size INTEGER NOT NULL, modified INTEGER NOT NULL, partial BLOB, full BLOB, PRIMARY KEY (volume, file)) WITHOUT ROWID;",
        """
        CREATE TABLE snapshots (id INTEGER PRIMARY KEY, root TEXT NOT NULL, at INTEGER NOT NULL, used INTEGER NOT NULL, total INTEGER NOT NULL, bytes INTEGER NOT NULL, data BLOB NOT NULL);
        CREATE INDEX snapshots_root ON snapshots (root, at);
        """,
    ];

    private readonly string _path;

    public Database(string? path = null) : this(path, Migrations) { }

    internal Database(string? path, IReadOnlyList<string> migrations)
    {
        _path = path ?? AppPaths.Database;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        try { Migrate(migrations); }
        catch (SqliteException e) when (e.SqliteErrorCode is 11 or 26) { SetAside(".bozuk"); Migrate(migrations); }
    }

    public static int LatestSchema => Migrations.Length;

    public SqliteConnection Open()
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _path, Pooling = false }.ToString());
        try
        {
            c.Open();
            using var q = c.CreateCommand();
            q.CommandText = "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL; PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;";
            q.ExecuteNonQuery();
            return c;
        }
        catch { c.Dispose(); throw; } // açık kalan bağlantı bozuk dosyanın kenara alınmasını engeller
    }

    private void Migrate(IReadOnlyList<string> migrations)
    {
        using (var c = Open())
        {
            var at = Convert.ToInt32(Scalar(c, "PRAGMA user_version"));
            if (at <= migrations.Count)
            {
                for (; at < migrations.Count; at++)
                {
                    using var t = c.BeginTransaction();
                    Run(c, t, migrations[at]);
                    Run(c, t, $"PRAGMA user_version = {at + 1}");
                    t.Commit();
                }
                return;
            }
        }
        // Daha yeni bir sürümün dosyası: anlamadığımız şemaya yazmayız, dosyayı saklayıp yenisiyle başlarız.
        SetAside(".yeni-surum");
        Migrate(migrations);
    }

    private void SetAside(string suffix)
    {
        SqliteConnection.ClearAllPools();
        foreach (var end in new[] { "", "-wal", "-shm" })
            if (File.Exists(_path + end)) File.Move(_path + end, _path + suffix + end, overwrite: true);
    }

    internal static object? Scalar(SqliteConnection c, string sql)
    {
        using var q = c.CreateCommand();
        q.CommandText = sql;
        return q.ExecuteScalar();
    }

    internal static void Run(SqliteConnection c, SqliteTransaction? t, string sql, params (string, object?)[] values)
    {
        using var q = c.CreateCommand();
        (q.Transaction, q.CommandText) = (t, sql);
        foreach (var (k, v) in values) q.Parameters.AddWithValue(k, v ?? DBNull.Value);
        q.ExecuteNonQuery();
    }
}
