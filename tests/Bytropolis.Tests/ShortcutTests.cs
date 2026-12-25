using Bytropolis.Shared;

namespace Bytropolis.Tests;

public sealed class ShortcutTests : IDisposable
{
    private readonly TempFolder _t = new();
    public void Dispose() => _t.Dispose();

    [Fact]
    public void Switching_a_shortcut_off_leaves_another_copys_shortcut_alone()
    {
        string link = _t.Path + @"\Bytropolis.lnk", mine = _t.Path + @"\kopya", other = _t.Path + @"\kopya 2";
        Integration.Link(link, other, on: true);
        Integration.Link(link, mine, on: false);
        Assert.True(File.Exists(link));
        Integration.Link(link, other, on: false);
        Assert.False(File.Exists(link));
    }

    [Fact]
    public void A_registry_command_belongs_only_to_the_copy_it_opens()
    {
        Assert.True(Integration.Opens("\"C:\\P\\Kopya\\current\\Bytropolis.exe\" --tray", @"c:\p\kopya"));
        Assert.False(Integration.Opens("\"C:\\P\\Kopya 2\\current\\Bytropolis.exe\" --tray", @"C:\P\Kopya"));
        Assert.False(Integration.Opens(null, @"C:\P\Kopya"));
    }
}
