using Bytropolis.Core;
using Bytropolis.Core.Model;
using Bytropolis.Storage;

namespace Bytropolis.Tests;

public class CoreTests
{
    private static DiskEntry F(string n, long s) => new() { Name = n, Logical = s, Allocated = s };
    private static DiskEntry D(string n) => new() { Name = n, Flags = NodeFlags.Directory };

    [Fact]
    public void Compacting_the_tree_changes_nothing_you_can_see()
    {
        var t = new DiskTree(@"X:\kök");
        var folders = Enumerable.Range(0, 50).Select(i => t.Add(0, new DiskEntry { Name = "k" + i, Flags = NodeFlags.Directory })).ToArray();
        foreach (var f in folders) for (var i = 0; i < 40; i++) t.Add(f, new DiskEntry { Name = "index" + i + ".js", Logical = i, Allocated = i * 4096 });
        string[] Seen() => [.. Enumerable.Range(0, t.Count).Select(i => $"{t.PathOf(i)}|{t.Allocated(i)}|{t.Logical(i)}|{t.FileCount(i)}")];
        var before = Seen();
        t.Compact();
        Assert.Equal(before, Seen());
        // 50 klasördeki 2000 dosyanın yalnız 40 ayrı adı var; her ad bir kez tutulur.
        string[] distinct = [.. Enumerable.Range(0, t.Count).Select(t.Name).Distinct()];
        Assert.Equal(1 + distinct.Sum(n => n.Length + 1), t.PackedNameBytes);
        Assert.Equal("index7.js", t.Name(t.Find(@"X:\kök\k2\index7.js")));
        // Sıkıştırılan ağaç büyümeye devam edebilir.
        for (var i = 0; i < 2000; i++) t.Add(folders[0], new DiskEntry { Name = "yeni" + i, Allocated = 1 });
        Assert.Equal(2040, t.FileCount(folders[0]));
    }

    [Fact]
    public void Tree_keeps_totals_through_changes()
    {
        var t = new DiskTree(@"C:\kok");
        var a = t.Add(0, D("a"));
        var b = t.Add(0, D("b"));
        var f = t.Add(a, F("x.bin", 100));
        t.Add(a, F("y.bin", 50));
        t.Move(f, b);
        Assert.Equal((50L, 100L, 150L), (t.Allocated(a), t.Allocated(b), t.Allocated(0)));
        t.UpdateFile(f, F("x.bin", 300));
        Assert.Equal(350, t.Allocated(0));
        Assert.Equal(@"C:\kok\b\x.bin", t.PathOf(f));
        Assert.Equal(f, t.Find(@"c:\KOK\B\X.BIN"));
        t.Remove(b);
        Assert.Equal((50L, 1), (t.Allocated(0), t.FileCount(0)));
        Assert.False(t.IsValid(f));
        t.Clear(0);
        Assert.Equal((0L, 0), (t.Allocated(0), t.FileCount(0)));
    }

    [Theory]
    [InlineData("a.MP4", FileCategory.Video)]
    [InlineData("a.tar.gz", FileCategory.Archive)]
    [InlineData("adsız", FileCategory.Unknown)]
    [InlineData("nokta.", FileCategory.Unknown)]
    [InlineData(".gitignore", FileCategory.Unknown)]
    public void Category_comes_from_extension(string name, FileCategory c) => Assert.Equal(c, Categories.Of(name));

    [Fact]
    public void Texts_are_complete_and_placeholders_match()
    {
        var tr = Texts.Load("tr");
        var en = Texts.Load("en");
        foreach (var (k, v) in tr)
        {
            Assert.False(string.IsNullOrWhiteSpace(v), k);
            Assert.False(string.IsNullOrWhiteSpace(en[k]), k);
            for (var i = 0; i < 4; i++) Assert.True(v.Contains($"{{{i}") == en[k].Contains($"{{{i}"), $"{k}: {{{i}}}");
        }
    }

    [Fact]
    public void Log_masks_paths_and_user()
    {
        var text = PathMask.Text($"Hata: 'C:\\Users\\{Environment.UserName}\\Gizli Belge.pdf' açılamadı");
        Assert.DoesNotContain("Gizli", text);
        Assert.DoesNotContain(Environment.UserName, text);
        Assert.Contains("açılamadı", text);
        Assert.Equal(@"C:\…(3)", PathMask.Path(@"C:\a\b\c.txt"));
    }

    [Fact]
    public void Settings_survive_reload_and_broken_file()
    {
        using var t = new TempFolder();
        var p = Path.Combine(t.Path, "s.json");
        var s = new SettingsStore(p);
        s.Update(x => x with { Language = "tr", AbandonedDays = 1 });
        Assert.Equal("tr", new SettingsStore(p).Current.Language);
        Assert.Equal(30, new SettingsStore(p).Current.AbandonedDays);
        File.WriteAllText(p, "{ bozuk");
        Assert.Equal("system", new SettingsStore(p).Current.Language);
        Assert.True(File.Exists(p + ".bozuk"));
        Assert.Throws<InvalidDataException>(() => new SettingsStore(p).Import(p + ".bozuk"));
    }

    [Fact]
    public void Imported_settings_cannot_remove_protection()
    {
        using var t = new TempFolder();
        var mine = new SettingsStore(t.Path + @"\a.json");
        mine.Update(s => s with { UserProtected = [@"C:\Aile", @"C:\İş"], AbandonedDays = 90 });
        var other = new SettingsStore(t.Path + @"\b.json");
        other.Update(s => s with { UserProtected = [@"c:\aile", @"D:\Yedek"], CityTheme = "neon", SnapshotLimitMb = 1 });
        other.Export(t.Path + @"\disari.json");
        mine.Import(t.Path + @"\disari.json");
        Assert.Equal([@"C:\Aile", @"C:\İş", @"D:\Yedek"], mine.Current.UserProtected);
        Assert.Equal(("neon", 365, 10), (mine.Current.CityTheme, mine.Current.AbandonedDays, mine.Current.SnapshotLimitMb));
        Assert.Equal(mine.Current.UserProtected, new SettingsStore(t.Path + @"\a.json").Current.UserProtected);
    }

    [Fact]
    public void Badges_only_describe_what_happened()
    {
        Assert.Empty(Badges.For(0, false, false, TimeSpan.FromDays(29)));
        Assert.Equal(["first"], Badges.For(Badges.RenewalBytes - 1, true, false, TimeSpan.Zero));
        Assert.Equal(Badges.All, Badges.For(Badges.RenewalBytes, true, true, TimeSpan.FromDays(30)));
        Assert.All(Badges.All, b => Assert.NotEqual("badge." + b, new Texts()["badge." + b]));
    }

    [Fact]
    public void Packed_names_come_back_exactly()
    {
        string[] names = ["rapor.txt", "Çağrı ÿ.pdf", "写真\U0001F600.jpg", "yarım\ud800.bin", new string('a', 200), new string('ğ', 255), "rapor.txt"];
        var t = new DiskTree(@"C:\x");
        foreach (var n in names) t.Add(0, new DiskEntry { Name = n, Logical = 1, Allocated = 1 });
        for (var round = 0; round < 2; round++)
        {
            t.Compact();
            Assert.Equal(@"C:\x", t.RootPath);
            Assert.Equal(names, Enumerable.Range(1, names.Length).Select(t.Name));
            Assert.Equal(3, t.Find("c:\\X\\写真\U0001F600.JPG"));
            Assert.True(t.NameContains(1, "POR.T"));
            Assert.False(t.NameContains(1, "yok"));
        }
        t.Rename(1, "yeni.txt");
        var late = t.Add(0, new DiskEntry { Name = "sonradan.txt" });
        Assert.Equal(("yeni.txt", "rapor.txt", "sonradan.txt"), (t.Name(1), t.Name(7), t.Name(late)));
        t.Compact();
        Assert.Equal(("yeni.txt", "rapor.txt", late), (t.Name(1), t.Name(7), t.Find(@"C:\x\SONRADAN.txt")));
    }
}
