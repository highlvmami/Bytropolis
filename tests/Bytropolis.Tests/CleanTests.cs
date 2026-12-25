using Bytropolis.Core;
using Bytropolis.Core.Model;
using Bytropolis.Core.Rules;

namespace Bytropolis.Tests;

public sealed class CleanTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
    private const long MB = 1024 * 1024;
    private static DiskEntry F(string n, long mb, int days) => new() { Name = n, Logical = mb * MB, Allocated = mb * MB, Created = Now.AddDays(-days).Ticks, Modified = Now.AddDays(-days).Ticks, Accessed = Now.AddDays(-days).Ticks };
    private static DiskEntry D(string n, int days = 100, NodeFlags more = 0) => new() { Name = n, Flags = NodeFlags.Directory | more, Created = Now.AddDays(-days).Ticks, Modified = Now.AddDays(-days).Ticks, Accessed = Now.AddDays(-days).Ticks };

    private static int Dir(DiskTree t, string path)
    {
        var at = 0;
        foreach (var p in path.Split('\\')) at = t.FindChild(at, p) is >= 0 and var c ? c : t.Add(at, D(p));
        return at;
    }

    private static List<(string, CleanupKind)> Run(DiskTree t, Func<string, bool>? forbidden = null) =>
        [.. new Cleanup(t, new FolderRules(FindTests.Places), Now)
        {
            Allowed = i => forbidden?.Invoke(t.PathOf(i)) != true, Downloads = i => t.PathOf(i) == @"D:\Users\deniz\Downloads",
        }.Find().Select(i => (t.PathOf(i.Id), i.Kind)).OrderBy(i => i.Item1, StringComparer.Ordinal)];

    [Fact]
    public void Temp_folder_stays_and_only_its_old_content_is_suggested()
    {
        var t = new DiskTree("D:");
        var temp = Dir(t, @"Users\deniz\AppData\Local\Temp");
        t.Add(temp, F("eski.tmp", 5, 4));
        t.Add(temp, F("yeni.tmp", 5, 0));
        var busy = t.Add(temp, D("kurulum", 9));
        t.Add(busy, F("simdi.log", 1, 0));
        var found = Run(t, p => p == FindTests.Places.Temp);
        Assert.Equal([(FindTests.Places.Temp + @"\eski.tmp", CleanupKind.Temporary)], found);
    }

    [Fact]
    public void Project_output_is_suggested_only_when_untouched_for_a_month()
    {
        var t = new DiskTree("D:");
        foreach (var (name, days) in new[] { ("eski", 40), ("yeni", 3) })
        {
            var p = Dir(t, name);
            t.Add(p, F("package.json", 1, days));
            t.Add(t.Add(p, D("node_modules", 200)), F("a.js", 1, days));
        }
        Assert.Equal([(@"D:\eski\node_modules", CleanupKind.Rebuildable)], Run(t));
    }

    [Fact]
    public void Empty_folders_are_found_once_and_doubtful_ones_never()
    {
        var t = new DiskTree("D:");
        Dir(t, @"bos\ic\daha");
        t.Add(Dir(t, "dolu"), F("not.txt", 0, 9));
        t.Add(Dir(t, "sisli"), D("gizli", more: NodeFlags.AccessDenied));
        t.Add(Dir(t, "bagli"), D("bag", more: NodeFlags.Link));
        t.Add(0, D("dun", 0));
        Dir(t, @"depo\.git\refs\tags");
        Assert.Equal([(@"D:\bos", CleanupKind.Empty)], Run(t));
    }

    [Fact]
    public void Old_installers_count_only_in_downloads_and_program_files_are_left_alone()
    {
        var t = new DiskTree("D:");
        var down = Dir(t, @"Users\deniz\Downloads");
        t.Add(down, F("kurulum.exe", 90, 120));
        t.Add(down, F("taze.exe", 90, 10));
        t.Add(down, F("tatil.mp4", 90, 120));
        var game = Dir(t, @"oyunlar\oyun");
        t.Add(game, F("oyun.exe", 90, 900));
        t.Add(Dir(t, @"oyunlar\oyun\film"), F("giris.mp4", 900, 900));
        t.Add(Dir(t, "videolar"), F("eski.mp4", 900, 900));
        t.Add(Dir(t, "videolar"), F("kucuk.mp4", 3, 900));
        t.Add(Dir(t, "videolar"), F("kitaplik.bilinmeyen", 900, 900));
        Assert.Equal([(@"D:\Users\deniz\Downloads\kurulum.exe", CleanupKind.Installer), (@"D:\videolar\eski.mp4", CleanupKind.Abandoned)], Run(t));
    }

    [Fact]
    public void Forbidden_places_are_never_suggested()
    {
        var t = new DiskTree("D:");
        Dir(t, @"yasak\bos");
        t.Add(Dir(t, "yasak"), F("eski.mp4", 900, 900));
        Assert.Empty(Run(t, p => p.StartsWith(@"D:\yasak", StringComparison.Ordinal)));
    }

    [Fact]
    public void Low_space_is_told_once_until_there_is_room_again()
    {
        const long GB = 1024 * MB;
        var w = new SpaceWatch();
        int Told(long free, long limit = 10) => w.Check([("C:", free * GB, 500 * GB), ("R:", 0, 1 * GB)], limit * GB).Count;
        Assert.Equal(0, Told(20));
        Assert.Equal(1, Told(9));
        Assert.Equal(0, Told(8));
        Assert.Equal(0, Told(11));
        Assert.Equal(0, Told(9));
        Assert.Equal(0, Told(30));
        Assert.Equal(1, Told(5));
        Assert.Equal(0, Told(1, limit: 0));
    }
}
