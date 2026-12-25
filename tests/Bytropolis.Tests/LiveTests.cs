using Bytropolis.Core.Model;
using Bytropolis.Operations;
using Bytropolis.Scanning;

namespace Bytropolis.Tests;

public sealed class LiveTests : IDisposable
{
    private readonly TempFolder _t = new();
    public void Dispose() => _t.Dispose();

    private async Task<DiskTree> Scan()
    {
        var s = new ScanSession(new() { Path = _t.Path });
        await s.RunAsync();
        return s.Tree;
    }

    private static void Same(DiskTree a, DiskTree b) =>
        Assert.Equal((a.Allocated(0), a.FileCount(0), FolderFacts.Of(a, 0).Stamp), (b.Allocated(0), b.FileCount(0), FolderFacts.Of(b, 0).Stamp));

    [Fact]
    public async Task Each_kind_of_change_is_recognised()
    {
        _t.File("buyur.txt", 100); _t.File("gider.txt"); _t.File("eski ad.txt"); _t.File(@"a\tasinir.txt", 9000); _t.File(@"klasor\ic\x.txt", 5000); _t.Dir("b");
        var tree = await Scan();
        int moved = tree.Find(_t.Path + @"\a\tasinir.txt"), folder = tree.Find(_t.Path + @"\klasor");
        _t.File("buyur.txt", 50_000); _t.File("yeni.txt", 10); _t.File(@"paket\alt\y.txt", 10);
        File.Delete(_t.Guard(_t.Path + @"\gider.txt"));
        File.Move(_t.Path + @"\eski ad.txt", _t.Path + @"\yeni ad.txt");
        File.Move(_t.Path + @"\a\tasinir.txt", _t.Path + @"\b\tasindi.txt");
        Directory.Move(_t.Path + @"\klasor", _t.Path + @"\b\klasor2");
        string[] dirty = ["buyur.txt", "yeni.txt", "paket", @"paket\alt", @"paket\alt\y.txt", "gider.txt", "eski ad.txt", "yeni ad.txt", @"a\tasinir.txt", @"b\tasindi.txt", "klasor", @"b\klasor2", "b", "a"];
        var kinds = TreePatch.Apply(tree, [.. dirty.Select(d => _t.Path + "\\" + d)]).Select(c => c.Kind).Order().ToList();
        Assert.Equal([ChangeKindOnDisk.Create, ChangeKindOnDisk.Create, ChangeKindOnDisk.Grow, ChangeKindOnDisk.Delete, ChangeKindOnDisk.Rename, ChangeKindOnDisk.Move, ChangeKindOnDisk.Move], kinds);
        Assert.Equal((_t.Path + @"\b\tasindi.txt", _t.Path + @"\b\klasor2"), (tree.PathOf(moved), tree.PathOf(folder)));
        Same(await Scan(), tree);
    }

    [Fact]
    public async Task Safe_save_pattern_is_one_growth()
    {
        var p = _t.File("belge.docx", 5000, 1);
        var tree = await Scan();
        _t.File("~tmp", 60_000, 2);
        File.Move(p, _t.Path + @"\belge.bak");
        File.Move(_t.Path + @"\~tmp", p);
        File.Delete(_t.Guard(_t.Path + @"\belge.bak"));
        var c = TreePatch.Apply(tree, [p, _t.Path + @"\~tmp", _t.Path + @"\belge.bak"]);
        Assert.Equal(ChangeKindOnDisk.Grow, Assert.Single(c).Kind);
        Same(await Scan(), tree);
    }

    [Fact]
    public async Task Arrival_is_a_finished_download_in_the_downloads_folder()
    {
        _t.File(@"Downloads\film.crdownload", 5000); _t.File(@"baska\x.txt", 10);
        var tree = await Scan();
        long? After(params string[] dirty) => Arrival.Of(tree, TreePatch.Apply(tree, [.. dirty.Select(d => _t.Path + "\\" + d)]), _t.Path + @"\downloads");
        _t.File(@"Downloads\yarim.part", 5000); _t.File(@"baska\y.txt", 5000);
        Assert.Null(After(@"Downloads\yarim.part", @"baska\y.txt"));
        File.Move(_t.Path + @"\Downloads\film.crdownload", _t.Path + @"\Downloads\film.mp4");
        Assert.True(After(@"Downloads\film.crdownload", @"Downloads\film.mp4") >= 5000);
        _t.File(@"Downloads\belge.pdf", 9000);
        Assert.True(After(@"Downloads\belge.pdf") >= 9000);
    }

    [Fact]
    public async Task Watched_tree_follows_a_burst_of_random_changes()
    {
        for (var i = 0; i < 30; i++) _t.File($@"d{i % 5}\{i}.bin", 1000 + i);
        var tree = await Scan();
        using var ready = new SemaphoreSlim(0);
        using var w = new LiveWatcher(_t.Path, _ => false) { Pace = TimeSpan.FromMilliseconds(50) };
        w.Ready += () => ready.Release();
        var r = new Random(7);
        for (var i = 0; i < 1500; i++)
        {
            string a = _t.Path + $@"\d{r.Next(8)}", f = a + $@"\{r.Next(60)}.bin";
            switch (r.Next(6))
            {
                case 0 when File.Exists(f): File.Delete(_t.Guard(f)); break;
                case 1 when File.Exists(f) && Directory.Exists(_t.Path + @"\d1"): File.Move(f, _t.Path + $@"\d1\m{i}.bin"); break;
                case 2 when Directory.Exists(a) && r.Next(4) == 0: Directory.Move(a, _t.Path + $@"\d{r.Next(4)}{i}"); break;
                default: Directory.CreateDirectory(a); File.WriteAllBytes(f, new byte[r.Next(20_000)]); break;
            }
        }
        while (await ready.WaitAsync(1500)) TreePatch.Apply(tree, w.Take().Paths);
        Same(await Scan(), tree);
    }

    /// <summary>Çıkarılan USB'nin yerine: izlenen klasör ortadan kalkar.</summary>
    [Fact]
    public async Task Folder_that_disappears_is_reported()
    {
        var root = _t.Dir("usb");
        using var lost = new SemaphoreSlim(0);
        using var w = new LiveWatcher(root, _ => false);
        w.Lost += () => lost.Release();
        Directory.Delete(_t.Guard(root));
        Assert.True(await lost.WaitAsync(5000));
    }

    [Fact]
    public async Task Overflow_and_too_many_paths_are_not_silent()
    {
        using var ready = new SemaphoreSlim(0);
        using var w = new LiveWatcher(_t.Path, p => p.EndsWith(".yok")) { Pace = TimeSpan.FromMilliseconds(50) };
        w.Ready += () => ready.Release();
        w.Add("x.yok");
        Assert.False(await ready.WaitAsync(200));
        for (var i = 0; i <= LiveWatcher.MostPaths; i++) w.Add(@"D:\" + i);
        Assert.True(await ready.WaitAsync(2000));
        var b = w.Take();
        Assert.True(b.Overflow);
        Assert.Equal(LiveWatcher.MostPaths + 1, b.Events);
        Assert.False(w.Take().Overflow);
    }
}
