using Bytropolis.Core.Rules;
using Bytropolis.Operations;
using Bytropolis.Scanning;
using Bytropolis.Storage;

namespace Bytropolis.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly TempFolder _t = new();
    public void Dispose() => _t.Dispose();
    private string Db => _t.Path + @"\a.db";

    [Fact]
    public void History_is_written_before_and_after_the_change()
    {
        var log = new ChangeLog(new Database(Db));
        var batch = log.NextBatch();
        var id = log.Begin(batch, ChangeKind.Recycle, @"D:\a", true, 10, 3);
        Assert.Equal(ChangeLog.Unfinished, log.Read()[0].Outcome);
        log.End(id, 0, null, @"D:\$Recycle.Bin\S\$R1", null);
        var row = new ChangeLog(new Database(Db)).Read(batch)[0];
        Assert.Equal((0, true, 3, @"D:\$Recycle.Bin\S\$R1"), (row.Outcome, row.Folder, row.Files, row.Bin));
        log.Restored(id);
        Assert.Null(log.Read()[0].Bin);
        log.Clear();
        Assert.Empty(log.Read());
    }

    [Fact]
    public void Broken_migration_leaves_the_old_schema()
    {
        _ = new Database(Db, ["CREATE TABLE a (x)"]);
        Assert.ThrowsAny<Exception>(() => new Database(Db, ["CREATE TABLE a (x)", "CREATE TABLE b (x); bozuk sql"]));
        using (var c = new Database(Db, ["CREATE TABLE a (x)"]).Open())
        {
            Assert.Equal(1L, Database.Scalar(c, "PRAGMA user_version"));
            Assert.Equal(0L, Database.Scalar(c, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'b'"));
        }
        using var d = new Database(Db, ["CREATE TABLE a (x)", "CREATE TABLE b (x)"]).Open();
        Assert.Equal(2L, Database.Scalar(d, "PRAGMA user_version"));
    }

    [Fact]
    public void Damaged_or_newer_file_is_set_aside_not_overwritten()
    {
        File.WriteAllText(Db, "bu bir veritabanı değil, en az yüz bayt olsun diye uzatılmış bir metin. bu bir veritabanı değil, en az yüz bayt.");
        Assert.Empty(new ChangeLog(new Database(Db)).Read());
        Assert.True(File.Exists(Db + ".bozuk"));
        using (var c = new Database(Db).Open()) Database.Run(c, null, "PRAGMA user_version = 999");
        Assert.Empty(new ChangeLog(new Database(Db)).Read());
        Assert.True(File.Exists(Db + ".yeni-surum"));
    }

    [Fact]
    public async Task Patched_tree_equals_a_fresh_scan()
    {
        _t.File(@"a\1.txt", 5000);
        _t.File(@"a\b\2.txt", 9000);
        _t.File("c.txt", 100);
        var scan = new ScanSession(new() { Path = _t.Path });
        await scan.RunAsync();
        var tree = scan.Tree;
        _t.File(@"a\1.txt", 70_000);
        _t.File(@"yeni\derin\3.txt", 12_000);
        File.Delete(_t.Guard(_t.Path + @"\c.txt"));
        TreePatch.Refresh(tree, _t.Path + @"\a\1.txt");
        TreePatch.Refresh(tree, _t.Path + @"\yeni");
        Assert.Equal(-1, TreePatch.Refresh(tree, _t.Path + @"\c.txt"));
        var fresh = new ScanSession(new() { Path = _t.Path });
        await fresh.RunAsync();
        Assert.Equal((fresh.Tree.Allocated(0), fresh.Tree.FileCount(0), FolderFacts.Of(fresh.Tree, 0).Stamp), (tree.Allocated(0), tree.FileCount(0), FolderFacts.Of(tree, 0).Stamp));
        TreePatch.Reload(tree, _t.Path);
        Assert.Equal((fresh.Tree.Allocated(0), FolderFacts.Of(fresh.Tree, 0).Stamp), (tree.Allocated(0), FolderFacts.Of(tree, 0).Stamp));
    }

    [Fact]
    public void Warnings_name_the_real_risk()
    {
        _t.Dir(@"proje\.git");
        var f = _t.File(@"proje\src\a.cs");
        var w = new Warnings(new FolderRules(FindTests.Places), [@"D:\Users\deniz\OneDrive"]);
        Assert.Contains("warn.project", w.For(f, Zone.Free, false, false, false).Keys);
        Assert.Empty(w.For(_t.Path + @"\proje\bin", Zone.Free, true, false, false).Keys);
        Assert.Equal((Risk.High, "warn.git"), (w.For(_t.Path + @"\proje", Zone.Free, false, true, false).Risk, w.For(_t.Path + @"\proje", Zone.Free, false, true, false).Keys[0]));
        Assert.Contains("warn.cloud", w.For(@"D:\Users\deniz\OneDrive\a.docx", Zone.Free, false, false, false).Keys);
        Assert.DoesNotContain("warn.cloud", w.For(@"D:\Users\deniz\OneDriveYedek\a.docx", Zone.Free, false, false, false).Keys);
        Assert.Equal(Risk.High, w.For(@"D:\Users\deniz\AppData\Roaming\X\a", Zone.Caution, false, false, false).Risk);
    }
}
