using Bytropolis.Core.Model;
using Bytropolis.Core.Rules;

namespace Bytropolis.Tests;

public class FindTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
    internal static readonly KnownLocations Places = new()
    {
        Windows = @"D:\Win", ProgramFolders = [@"D:\Program Files"], ProgramData = @"D:\ProgramData", Profile = @"D:\Users\deniz",
        LocalAppData = @"D:\Users\deniz\AppData\Local", RoamingAppData = @"D:\Users\deniz\AppData\Roaming", Temp = @"D:\Users\deniz\AppData\Local\Temp",
    };

    private static DiskEntry F(string n, long s, int days = 0) => new() { Name = n, Logical = s, Allocated = s, Created = Now.AddDays(-days - 50).Ticks, Modified = Now.AddDays(-days).Ticks, Accessed = Now.AddDays(-days - 9).Ticks };
    private static DiskEntry D(string n) => new() { Name = n, Flags = NodeFlags.Directory };

    [Fact]
    public void Filters_work_alone_and_together()
    {
        var t = new DiskTree(@"D:");
        var a = t.Add(0, D("a"));
        var old = t.Add(a, F("Tatil.mp4", 900, 800));
        var fresh = t.Add(a, F("tatil notu.txt", 10));
        var other = t.Add(0, F("İzmir.mp4", 500, 5));
        List<int> Find(SearchFilter f) { var r = TreeQuery.Search(t, f, Now); r.Sort(); return r; }
        Assert.Equal([old, fresh], Find(new() { Text = "TATİL" }));
        Assert.Equal([other], Find(new() { Text = "izmir" }));
        Assert.Equal([old, other], Find(new() { Categories = new HashSet<int> { (int)FileCategory.Video } }));
        Assert.Equal([old], Find(new() { Categories = new HashSet<int> { (int)FileCategory.Video }, OlderDays = 365, MinBytes = 100, Text = "tatil", Root = a }));
        Assert.Equal([fresh], Find(new() { NewerDays = 1 }));
        Assert.Empty(Find(new()));
    }

    [Fact]
    public void Last_use_is_the_newest_of_three_dates()
    {
        var t = new DiskTree(@"D:");
        var f = t.Add(0, new() { Name = "a", Created = 30, Modified = 10, Accessed = 20 });
        Assert.Equal(30, t.LastUsed(f));
    }

    [Theory]
    [InlineData("node_modules", "package.json", true)]
    [InlineData("node_modules", "baska.txt", false)]
    [InlineData("bin", "Uygulama.csproj", true)]
    [InlineData("bin", "package.json", false)]
    [InlineData("target", "Cargo.toml", true)]
    [InlineData("target", "not.txt", false)]
    [InlineData(".venv", "pyproject.toml", true)]
    public void Output_folder_counts_only_beside_its_project_file(string folder, string beside, bool expected)
    {
        var t = new DiskTree(@"D:");
        var p = t.Add(0, D("proje"));
        var f = t.Add(p, D(folder));
        t.Add(p, F(beside, 1));
        Assert.Equal(expected ? FolderKind.Regenerable : FolderKind.Ordinary, new FolderRules(Places).Classify(t, f).Kind);
    }

    [Fact]
    public void Only_known_caches_are_temporary()
    {
        var r = new FolderRules(Places);
        Assert.Equal(FolderKind.Temporary, r.CacheRule(Places.Temp).Kind);
        Assert.Equal(FolderKind.Ordinary, r.CacheRule(Places.LocalAppData).Kind);
        Assert.Equal(FolderKind.Ordinary, r.CacheRule(@"D:\Temp").Kind);
        Assert.True(r.IsInsideCache(Places.Temp + @"\a\b"));
        Assert.False(r.IsInsideCache(Places.Temp + "2"));
    }

    [Theory]
    [InlineData(@"D:\Program Files\Ornek\a\b.dll", "Ornek")]
    [InlineData(@"D:\Oyunlar\steamapps\common\Kale\x.pak", "Kale")]
    [InlineData(@"D:\Users\deniz\AppData\Local\Programs\Editor\e.exe", "Editor")]
    [InlineData(@"D:\Users\deniz\AppData\Local\Packages\Firma.Uygulama_8wek\x", "Firma.Uygulama")]
    [InlineData(@"D:\Users\deniz\Belge.txt", null)]
    public void Owner_is_named_only_when_known(string path, string? app) => Assert.Equal(app, new AppOwner(Places).Of(path));
}
