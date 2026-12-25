using System.Runtime.InteropServices;
using System.Text;
using Bytropolis.Core.Rules;
using Bytropolis.Operations;

namespace Bytropolis.Tests;

/// <summary>Yasak bölgeler (Y1–Y7) ve korumayı atlatma denemeleri.</summary>
public sealed partial class ProtectionTests : IDisposable
{
    private readonly TempFolder _t = new();
    private static readonly KnownLocations Fake = FindTests.Places with
    {
        ShellFolders = [@"D:\Users\deniz\Desktop", @"D:\Users\deniz\Downloads"], Own = [@"D:\Users\deniz\AppData\Local\BytropolisData"],
    };

    public void Dispose() => _t.Dispose();

    [Theory]
    // Y1: sistem yerleri, her sürücünün kökünde
    [InlineData(@"D:\Win\System32\a.dll", Zone.Forbidden)]
    [InlineData(@"D:\win", Zone.Forbidden)]
    [InlineData(@"E:\Windows\notepad.exe", Zone.Forbidden)]
    [InlineData(@"E:\Program Files\A\a.exe", Zone.Forbidden)]
    [InlineData(@"D:\ProgramData\x", Zone.Forbidden)]
    [InlineData(@"D:\System Volume Information\x", Zone.Forbidden)]
    [InlineData(@"D:\$Recycle.Bin\S-1-5\x", Zone.Forbidden)]
    [InlineData(@"C:\pagefile.sys", Zone.Forbidden)]
    [InlineData(@"C:\hiberfil.sys", Zone.Forbidden)]
    [InlineData(@"C:\swapfile.sys", Zone.Forbidden)]
    [InlineData(@"C:\bootmgr", Zone.Forbidden)]
    [InlineData(@"C:\EFI\a", Zone.Forbidden)]
    [InlineData(@"C:\", Zone.Forbidden)]
    [InlineData(@"C:", Zone.Forbidden)]
    [InlineData(@"D:\Users", Zone.Forbidden)]
    [InlineData(@"D:\Users\deniz", Zone.Forbidden)]
    [InlineData(@"D:\Users\baskasi", Zone.Forbidden)]
    [InlineData(@"D:\Users\deniz\ntuser.dat.LOG1", Zone.Forbidden)]
    [InlineData(@"D:\Users\deniz\Desktop", Zone.Forbidden)]
    [InlineData(@"D:\Users\deniz\AppData", Zone.Forbidden)]
    [InlineData(@"D:\Users\deniz\AppData\Local\BytropolisData\settings.json", Zone.Forbidden)]
    // Y5: AppData dikkat ister, bilinen önbellek istemez
    [InlineData(@"D:\Users\deniz\AppData\Roaming\Firma\a.json", Zone.Caution)]
    [InlineData(@"D:\Users\deniz\AppData\Local\Temp\a.tmp", Zone.Free)]
    [InlineData(@"D:\Users\deniz\AppData\Local\Temp", Zone.Forbidden)]
    // Y6: kullanıcının koruduğu yer, içi ve üstü
    [InlineData(@"D:\Aile\2020\a.jpg", Zone.Forbidden)]
    [InlineData(@"D:\Aile", Zone.Forbidden)]
    [InlineData(@"D:\Ailem\a.jpg", Zone.Free)]
    [InlineData(@"D:\Users\deniz\Desktop\a.txt", Zone.Free)]
    [InlineData(@"D:\Programlar\a.txt", Zone.Free)]
    // Atlatma denemeleri ve Y7: anlaşılmayan yol reddedilir
    [InlineData(@"D:\Belge\..\Win\a.dll", Zone.Forbidden)]
    [InlineData(@"D:/win/system32", Zone.Forbidden)]
    [InlineData(@"\\?\D:\WIN\a.dll", Zone.Forbidden)]
    [InlineData(@"\\.\D:\Win\a.dll", Zone.Forbidden)]
    [InlineData(@"\\?\GLOBALROOT\Device\HarddiskVolume3\Windows", Zone.Forbidden)]
    [InlineData(@"D:\Win.\a.dll", Zone.Forbidden)]
    [InlineData(@"D:\Win \a.dll", Zone.Forbidden)]
    [InlineData(@"D:\pagefile.sys. ", Zone.Forbidden)]
    [InlineData(@"\\sunucu\pay\a.txt", Zone.Forbidden)]
    [InlineData(@"\\localhost\D$\Win\a", Zone.Forbidden)]
    [InlineData(@"D:\Belge\a.txt:gizli", Zone.Forbidden)]
    [InlineData(@"D:goreli.txt", Zone.Forbidden)]
    [InlineData(@"goreli.txt", Zone.Forbidden)]
    [InlineData("D:\\a\0b", Zone.Forbidden)]
    [InlineData("", Zone.Forbidden)]
    [InlineData("   ", Zone.Forbidden)]
    public void Zone_of_path(string path, Zone zone) =>
        Assert.Equal(zone, new ProtectionPolicy(Fake, new FolderRules(Fake), [@"D:\Aile\2020"]).ZoneOf(path).Zone);

    /// <summary>Gerçek dosyalarla: korunan yer testin kendi klasörünün içindedir.</summary>
    private ProtectionPolicy Local(params string[] user)
    {
        var at = Fake with { Windows = _t.Dir("Sistem"), Temp = @"Z:\yok" };
        return new(at, new FolderRules(at), user);
    }

    [Fact]
    public void Ordinary_file_is_allowed() => Assert.True(Local().CheckForChange(_t.File(@"serbest\a.txt")).Allowed);

    [Fact]
    public void Missing_file_is_refused() => Assert.False(Local().CheckForChange(Path.Combine(_t.Path, "yok.txt")).Allowed);

    [Fact]
    public void Junction_into_a_protected_place_is_refused()
    {
        var p = Local();
        _t.File(@"Sistem\onemli.dll");
        _t.Link("/J", "masum", Path.Combine(_t.Path, "Sistem"));
        Assert.True(p.ZoneOf(_t.Path + @"\masum\onemli.dll").Allowed); // yalnız ada bakan denetim yetmez
        Assert.Equal("zone.system", p.CheckForChange(_t.Path + @"\masum\onemli.dll").Reason);
        Assert.Equal("zone.link", p.CheckForChange(_t.Path + @"\masum").Reason);
    }

    [Fact]
    public void Protecting_a_junction_protects_what_it_points_to()
    {
        var file = _t.File(@"gercek\foto.jpg");
        _t.Link("/J", "kestirme", Path.Combine(_t.Path, "gercek"));
        Assert.False(Local(_t.Path + @"\kestirme").CheckForChange(file).Allowed);
    }

    [Fact]
    public void Short_name_does_not_slip_through()
    {
        var at = Fake with { Windows = _t.Dir("Cok Uzun Sistem Klasoru"), Temp = @"Z:\yok" };
        _t.File(@"Cok Uzun Sistem Klasoru\onemli dosya.dll");
        var b = new StringBuilder(500);
        Assert.NotEqual(0, GetShortPathName(at.Windows, b, 500));
        Assert.SkipWhen(b.ToString().EndsWith("Klasoru", StringComparison.Ordinal), "Bu sürücüde kısa ad kapalı.");
        Assert.False(new ProtectionPolicy(at, new FolderRules(at)).CheckForChange(b + @"\onemli dosya.dll").Allowed);
    }

    [Fact]
    public void Another_windows_is_recognised_by_its_kernel()
    {
        _t.File(@"eski disk\Winnt\System32\ntoskrnl.exe");
        var f = _t.File(@"eski disk\Winnt\System32\drivers\a.sys");
        Assert.Equal("zone.system", Local().CheckForChange(f).Reason);
        Assert.Equal("zone.system", Local().CheckForChange(_t.Path + @"\eski disk\Winnt").Reason);
    }

    [Theory]
    [InlineData(@"{0}\serbest\a.txt.")]
    [InlineData(@"{0}\serbest\a.txt ")]
    [InlineData(@"{0}\serbest\.\a.txt")]
    [InlineData(@"{0}\serbest\x\..\a.txt")]
    [InlineData(@"{0}\serbest\a.txt::$DATA")]
    public void Path_that_is_not_plain_is_refused(string pattern)
    {
        _t.File(@"serbest\a.txt");
        Assert.False(Local().CheckForChange(string.Format(null, pattern, _t.Path)).Allowed);
    }

    [Fact]
    public void Real_system_places_are_learned_and_refused()
    {
        var at = KnownLocations.FromSystem();
        var p = new ProtectionPolicy(at, new FolderRules(at));
        foreach (var path in new[] { at.Windows, at.ProgramData, at.Profile, at.LocalAppData, Path.GetPathRoot(at.Windows)!, Environment.SystemDirectory }.Concat(at.ProgramFolders).Concat(at.ShellFolders))
            Assert.False(p.CheckForChange(path).Allowed, "izin verildi");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetShortPathName(string path, StringBuilder buffer, int size);
}
