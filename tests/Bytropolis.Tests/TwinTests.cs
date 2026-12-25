using Bytropolis.Core.Rules;
using Bytropolis.Duplicates;
using Bytropolis.Operations;
using Bytropolis.Scanning;
using Bytropolis.Storage;

namespace Bytropolis.Tests;

public sealed class TwinTests : IDisposable
{
    private readonly TempFolder _t = new();
    private readonly Cache _cache = new();
    public void Dispose() => _t.Dispose();

    private sealed class Cache : IHashCache
    {
        private readonly Dictionary<(uint, ulong, long, long), (byte[]?, byte[]?)> _all = [];
        public (byte[]? Partial, byte[]? Full) Get(uint v, ulong f, long s, long m) => _all.GetValueOrDefault((v, f, s, m));
        public void Put(uint v, ulong f, long s, long m, byte[]? p, byte[]? h) => _all[(v, f, s, m)] = (p, h);
        public void Flush() { }
    }

    private TwinFile Of(string path)
    {
        var i = FileProbe.Identify(path)!.Value;
        return new(path, i.Size, i.ModifiedUtcTicks, File.GetCreationTimeUtc(path).Ticks, i.FileId);
    }

    private async Task<(IReadOnlyList<TwinGroup> Groups, TwinFinder Finder)> Find(params string[] paths)
    {
        var f = new TwinFinder([.. paths.Select(Of)], _cache, default);
        return (await f.RunAsync(), f);
    }

    [Fact]
    public async Task Same_size_head_and_tail_but_different_middle_is_not_a_twin()
    {
        var a = _t.File("a.bin", 1_000_000, 1);
        var b = _t.File("b.bin", 1_000_000, 1);
        using (var s = File.OpenWrite(b)) { s.Position = 500_000; s.WriteByte(2); }
        Assert.Empty((await Find(a, b)).Groups);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(100_000)]
    [InlineData(131_072)]
    [InlineData(131_073)]
    [InlineData(3_000_000)]
    public async Task Twins_are_found_and_the_kept_copy_is_not_counted(int size)
    {
        var (g, f) = await Find(_t.File("a.bin", size, 1), _t.File("b.bin", size, 1), _t.File(@"x\c.bin", size, 1), _t.File("d.bin", size, 2));
        Assert.Equal((3, size * 2L), (Assert.Single(g).Files.Count, g[0].Saves));
        Assert.Equal((TwinState.Done, f.Total), (f.State, f.Done));
    }

    [Fact]
    public async Task Unique_sizes_are_never_opened_and_second_run_reads_nothing()
    {
        string a = _t.File("a.bin", 300_000, 1), b = _t.File("b.bin", 300_000, 1), c = _t.File("c.bin", 300_001, 1);
        Assert.DoesNotContain(c, (await Find(a, b, c)).Finder.Opened);
        Assert.Empty((await Find(a, b, c)).Finder.Opened);
        File.AppendAllText(b, "x");
        File.WriteAllBytes(b, File.ReadAllBytes(b)[..300_000]);
        Assert.Equal([b], (await Find(a, b, c)).Finder.Opened);
    }

    [Fact]
    public async Task Empty_files_hard_links_and_changed_files_stay_out()
    {
        string a = _t.File("a.bin", 5000, 1), b = _t.Path + @"\b.bin", z1 = _t.File("z1", 0), z2 = _t.File("z2", 0);
        _t.Link("/H", "b.bin", a);
        Assert.Empty((await Find(a, b, z1, z2)).Groups);
        string c = _t.File("c.bin", 7000, 1), d = _t.File("d.bin", 7000, 1);
        TwinFile[] seen = [Of(c), Of(d)];
        File.AppendAllText(d, "x");
        Assert.Empty(await new TwinFinder(seen, _cache, default).RunAsync());
    }

    [Fact]
    public async Task Oldest_is_suggested_then_the_shortest_path()
    {
        string a = _t.File(@"uzun klasör\a.bin", 5000, 1), b = _t.File("b.bin", 5000, 1);
        var time = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetCreationTimeUtc(a, time);
        var g = (await Find(a, b)).Groups[0];
        Assert.Equal((a, "twins.reason.oldest"), (g.Files[g.Suggested].Path, g.Reason));
        File.SetCreationTimeUtc(b, time);
        g = (await Find(a, b)).Groups[0];
        Assert.Equal((b, "twins.reason.shortest"), (g.Files[g.Suggested].Path, g.Reason));
    }

    private static ChangeTarget Target(TwinFile f) => new(f.Path, false, f.Size, 1, f.FileId, f.Size, f.Modified, 0);

    [Fact]
    public async Task Whole_group_can_never_go_together()
    {
        string a = _t.File("a.bin", 5000, 1), b = _t.File(@"x\b.bin", 5000, 1);
        var rule = new LastCopyRule { Groups = (await Find(a, b)).Groups };
        ChangeTarget ta = Target(Of(a)), folder = new(_t.Path + @"\x", true, 5000, 1, 0, -1, 0, 0);
        Assert.Null(rule.Refuse(ta, [a], true));
        Assert.Equal("twins.lastCopy", rule.Refuse(ta, [a, b], false));
        Assert.Equal("twins.lastCopy", rule.Refuse(ta, [a, _t.Path + @"\x"], false));
        Assert.Null(rule.Refuse(folder, [folder.Path], true));
        Assert.Equal("twins.lastCopy", rule.Refuse(folder, [folder.Path, a.ToUpperInvariant()], false));
        // Kalan kopya arada değiştiyse artık kopya sayılmaz.
        File.AppendAllText(b, "x");
        Assert.Equal("twins.lastCopy", rule.Refuse(ta, [a], false));
        File.Delete(_t.Guard(b));
        Assert.Equal("twins.lastCopy", rule.Refuse(ta, [a], false));
    }

    [Fact]
    public async Task Content_is_compared_again_right_before_deleting()
    {
        string a = _t.File("a.bin", 5000, 1), b = _t.File("b.bin", 5000, 1);
        var rule = new LastCopyRule { Groups = (await Find(a, b)).Groups };
        // Tarihi ve boyutu korunarak değiştirilen dosya
        var time = File.GetLastWriteTimeUtc(b);
        using (var s = File.OpenWrite(b)) { s.Position = 2500; s.WriteByte(9); }
        File.SetLastWriteTimeUtc(b, time);
        Assert.Equal("twins.differs", rule.Refuse(Target(Of(a)), [a], true));
    }

    [Fact]
    public async Task Core_refuses_the_last_copy_without_the_ui()
    {
        string a = _t.File("a.bin", 5000, 1), b = _t.File("b.bin", 5000, 1);
        var rule = new LastCopyRule { Groups = (await Find(a, b)).Groups };
        var at = FindTests.Places with { Temp = @"Z:\yok" };
        var changer = new FileChanger(() => new ProtectionPolicy(at, new FolderRules(at)), rule);
        var r = await changer.RecycleAsync([Target(Of(_t.Guard(a))), Target(Of(_t.Guard(b)))], (_, _) => { }, default);
        Assert.All(r, x => Assert.Equal(Outcome.LastCopy, x.Outcome));
        Assert.True(File.Exists(a) && File.Exists(b));
    }

    [Fact]
    public async Task Pause_stops_reading_and_cancel_ends_it()
    {
        using var stop = new CancellationTokenSource();
        var f = new TwinFinder([.. Enumerable.Range(0, 40).Select(i => Of(_t.File($"{i}.bin", 400_000, 1)))], _cache, stop.Token);
        f.Pause();
        var run = f.RunAsync();
        await Task.Delay(200);
        Assert.Equal((TwinState.Paused, 0L), (f.State, f.Done));
        stop.Cancel();
        Assert.Empty(await run);
        Assert.Equal(TwinState.Canceled, f.State);
    }

    [Fact]
    public void Stored_hash_is_valid_only_for_the_same_size_and_date()
    {
        var c = new HashCache(new Database(_t.Path + @"\a.db"));
        c.Put(1, ulong.MaxValue, 10, 20, [1], [2]);
        c.Flush();
        Assert.Equal([2], c.Get(1, ulong.MaxValue, 10, 20).Full);
        Assert.Null(c.Get(1, ulong.MaxValue, 10, 21).Full);
        Assert.Null(c.Get(1, ulong.MaxValue, 11, 20).Full);
        c.Flush();
    }
}
