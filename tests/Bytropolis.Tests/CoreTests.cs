using Bytropolis.Core;
using Bytropolis.Core.Model;
using Bytropolis.Storage;

namespace Bytropolis.Tests;

public class CoreTests
{
    private static DiskEntry F(string n, long s) => new() { Name = n, Logical = s, Allocated = s };
    private static DiskEntry D(string n) => new() { Name = n, Flags = NodeFlags.Directory };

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
}
