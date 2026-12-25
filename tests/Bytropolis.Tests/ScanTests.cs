using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using Bytropolis.Core.Model;
using Bytropolis.Scanning;

namespace Bytropolis.Tests;

public sealed class ScanTests : IDisposable
{
    private readonly TempFolder _t = new();
    public void Dispose() => _t.Dispose();

    private DiskTree Scan(params string[] excluded)
    {
        var s = new ScanSession(new() { Path = _t.Path, Excluded = excluded });
        Assert.Equal(ScanState.Completed, s.RunAsync().GetAwaiter().GetResult());
        return s.Tree;
    }

    [Fact]
    public void Totals_match_files()
    {
        _t.File("a.txt", 10);
        _t.File("k/b.mp4", 5000);
        _t.File("k/l/c.zip", 100_000);
        _t.File("k/bos.dat", 0);
        var t = Scan();
        Assert.Equal(4, t.FileCount(0));
        Assert.Equal(105_010, t.Logical(0));
        Assert.True(t.Allocated(t.Find(_t.Path + "\\k\\l\\c.zip")) >= 100_000);
        Assert.Equal(FileCategory.Video, t.Category(t.Find(_t.Path + "\\k\\b.mp4")));
        Assert.Equal(0, t.Logical(t.Find(_t.Path + "\\k\\bos.dat")));
    }

    [Fact]
    public void Junction_loop_is_not_followed()
    {
        _t.File("k/a.bin", 1000);
        _t.Link("/J", "k/dongu", _t.Path);
        var t = Scan();
        Assert.Equal(1, t.FileCount(0));
        Assert.Equal(1000, t.Logical(0));
        Assert.True(t.Has(t.Find(_t.Path + "\\k\\dongu"), NodeFlags.Link));
    }

    [Fact]
    public void Hard_link_is_counted_once()
    {
        var a = _t.File("a.bin", 50_000);
        _t.Link("/H", "b.bin", a);
        var t = Scan();
        Assert.Equal(50_000, t.Logical(0));
        Assert.Single(t.Walk(0), i => t.Has(i, NodeFlags.HardLinkExtra));
    }

    [Fact]
    public void Hard_link_owner_does_not_depend_on_scan_order()
    {
        var a = _t.File("z/derin/a.bin", 50_000);
        _t.Dir("b");
        _t.Link("/H", "b/ikinci.bin", a);
        _t.Link("/H", "b/ilk.bin", a);
        for (var i = 0; i < 5; i++)
        {
            var t = Scan();
            var owner = Assert.Single(t.Walk(0), n => !t.IsDirectory(n) && !t.Has(n, NodeFlags.HardLinkExtra));
            Assert.Equal("ikinci.bin", t.Name(owner));
            Assert.Equal(50_000, t.Logical(t.Find(_t.Path + "\\b")));
            Assert.Equal(0, t.Logical(t.Find(_t.Path + "\\z")));
            Assert.Equal(50_000, t.Logical(0));
        }
    }

    [Fact]
    public void Locked_file_is_still_measured()
    {
        var a = _t.File("kilitli.bin", 7000);
        using var hold = new FileStream(a, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Equal(7000, Scan().Logical(0));
    }

    [Fact]
    public async Task Files_vanishing_during_scan_do_not_break_it()
    {
        for (var i = 0; i < 300; i++) _t.File($"k{i % 60}/alt{i}/f.bin", 10);
        var s = new ScanSession(new() { Path = _t.Path, Threads = 2 });
        var run = s.RunAsync();
        foreach (var i in Enumerable.Range(0, 60)) Directory.Delete(_t.Guard($"{_t.Path}\\k{i}"), true);
        Assert.Equal(ScanState.Completed, await run);
    }

    [Fact]
    public async Task Missing_folder_reports_instead_of_crashing()
    {
        var s = new ScanSession(new() { Path = _t.Path + "\\yok" });
        Assert.Equal(ScanState.Completed, await s.RunAsync());
        Assert.Equal(1, s.Progress.Denied + (s.Tree.FileCount(0) == 0 ? 1 : 0));
    }

    [Fact]
    public void Long_unicode_and_odd_names_are_read()
    {
        var deep = string.Join('\\', Enumerable.Range(0, 12).Select(i => new string('u', 28) + i));
        Directory.CreateDirectory(@"\\?\" + _t.Path + "\\" + deep);
        File.WriteAllBytes(@"\\?\" + _t.Path + "\\" + deep + "\\ğüşiöç İ 🏙️.txt", new byte[7]);
        File.WriteAllBytes(@"\\?\" + _t.Path + "\\sonda nokta.", new byte[5]);
        var t = Scan();
        Assert.True((_t.Path + deep).Length > 300);
        Assert.Equal(2, t.FileCount(0));
        Assert.True(t.Find(_t.Path + "\\" + deep + "\\ğüşiöç İ 🏙️.txt") > 0);
        Assert.True(t.Find(_t.Path + "\\sonda nokta.") > 0);
    }

    [Fact]
    public async Task Denied_folder_becomes_fog()
    {
        _t.File("gorunur.txt", 10);
        var dir = new DirectoryInfo(_t.Dir("kapali"));
        _t.File("kapali/x.txt", 10);
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var acl = dir.GetAccessControl();
        acl.AddAccessRule(rule);
        dir.SetAccessControl(acl);
        try
        {
            var s = new ScanSession(new() { Path = _t.Path });
            Assert.Equal(ScanState.Completed, await s.RunAsync());
            Assert.Equal(1, s.Progress.Denied);
            Assert.True(s.Tree.Has(s.Tree.Find(dir.FullName), NodeFlags.AccessDenied));
            Assert.Equal(1, s.Tree.FileCount(0));
        }
        finally
        {
            acl.RemoveAccessRule(rule);
            dir.SetAccessControl(acl);
        }
    }

    [Fact]
    public void Sparse_and_compressed_files_report_real_allocation()
    {
        var sparse = _t.File("seyrek.bin", 0);
        Run("fsutil", $"sparse setflag \"{sparse}\"");
        using (var f = File.OpenWrite(sparse)) { f.SetLength(20_000_000); }
        var packed = _t.File("sikisik.bin", 4_000_000);
        Run("compact", $"/c \"{packed}\"");
        var t = Scan();
        var s = t.Find(sparse);
        Assert.Equal(20_000_000, t.Logical(s));
        Assert.True(t.Allocated(s) < 1_000_000, $"seyrek: {t.Allocated(s)}");
        Assert.True(t.Allocated(t.Find(packed)) < 2_000_000, $"sıkışık: {t.Allocated(t.Find(packed))}");
    }

    [Fact]
    public void Windows_compact_files_are_not_shown_as_empty()
    {
        // Edge ve Office gibi programlar dosyalarını böyle sıkıştırır; klasör listesi bunlara 0 bayt der.
        var a = _t.File("k/dil.pak", 900_000);
        using var p = Process.Start(new ProcessStartInfo("compact.exe", ["/c", "/exe:xpress4k", a]) { CreateNoWindow = true, RedirectStandardOutput = true })!;
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        var t = Scan();
        Assert.Equal(900_000, t.Logical(0));
        Assert.InRange(t.Allocated(0), 1, 899_999);
    }

    [Fact]
    public void Cache_gives_back_the_same_tree_and_survives_damage()
    {
        _t.File("k/şehir 📁.txt", 1234);
        _t.File("k/l/b.mp4", 9000);
        var t = Scan();
        var cache = new Bytropolis.Storage.TreeCache(_t.Dir("onbellek"));
        cache.Save(t);
        var back = cache.Load(t.RootPath)!;
        Assert.Equal((t.Logical(0), t.Allocated(0), t.FileCount(0)), (back.Logical(0), back.Allocated(0), back.FileCount(0)));
        Assert.Equal(1234, back.Logical(back.Find(_t.Path + "\\k\\şehir 📁.txt")));
        var file = Directory.GetFiles(_t.Path + "\\onbellek").Single();
        File.WriteAllBytes(_t.Guard(file), File.ReadAllBytes(file)[..40]);
        Assert.Null(cache.Load(t.RootPath));
    }

    [Fact]
    public void Excluded_folder_and_pattern_are_skipped()
    {
        _t.File("kalan.txt", 10);
        _t.File("at/x.bin", 1000);
        _t.File("node_modules/y.bin", 1000);
        _t.File("z.tmp", 1000);
        var t = Scan(_t.Path + "\\at", "node_modules", "*.tmp");
        Assert.Equal(10, t.Logical(0));
        Assert.True(t.Has(t.Find(_t.Path + "\\at"), NodeFlags.Excluded));
    }

    [Fact]
    public async Task Cancel_reacts_within_a_second_and_pause_stops_progress()
    {
        for (var i = 0; i < 300; i++) _t.File($"d{i % 60}/s{i}/f.bin", 1);
        var s = new ScanSession(new() { Path = _t.Path, Threads = 1 });
        s.Pause();
        var run = s.RunAsync();
        await Task.Delay(150);
        Assert.Equal(0, s.Progress.Files);
        Assert.Equal(ScanState.Paused, s.Progress.State);
        var clock = Stopwatch.StartNew();
        s.Cancel();
        Assert.Equal(ScanState.Canceled, await run);
        Assert.True(clock.ElapsedMilliseconds < 1000);
    }

    [Theory]
    [InlineData(0x400000u, 0x9000101Au, NodeFlags.CloudOnly | NodeFlags.CloudSynced)]
    [InlineData(0x0u, 0x9000701Au, NodeFlags.CloudSynced)]
    [InlineData(0x10u, 0xA0000003u, NodeFlags.Directory | NodeFlags.Link)]
    [InlineData(0x10u, 0x9000101Au, NodeFlags.Directory | NodeFlags.CloudSynced)]
    public void Attributes_are_understood(uint attr, uint tag, NodeFlags expected) =>
        Assert.Equal(expected, DirectoryReader.FlagsOf(attr, tag));

    [Fact]
    public void Cloud_only_file_takes_no_local_space()
    {
        var t = new DiskTree("X:");
        t.Add(0, new DiskEntry { Name = "bulut.mp4", Flags = NodeFlags.CloudOnly, Logical = 900, Allocated = 900 });
        Assert.Equal(900, t.Logical(0));
        Assert.Equal(0, t.Allocated(0));
    }

    private static void Run(string exe, string args)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, args) { CreateNoWindow = true, RedirectStandardOutput = true })!;
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }
}
