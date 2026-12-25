using System.Diagnostics;
using Bytropolis.Shared;

namespace Bytropolis.Tests;

/// <summary>Güncelleme bekçisinin kararları (G9, G10). Kurulum ve açılış taklit edilir, dosyalar gerçektir.</summary>
public sealed class GuardTests : IDisposable
{
    private readonly TempFolder _t = new();
    private readonly string _folder;
    private readonly List<string> _applied = [];
    private int _starts;

    public GuardTests()
    {
        _folder = _t.Dir(@"veri\guard");
        _t.File(@"kur\Update.exe");
        Version("1.0.0");
        File.WriteAllText(_t.File(@"veri\settings.json"), "eski ayar");
        File.WriteAllText(_t.File(@"veri\bytropolis.db"), "eski veri");
        _t.File(@"veri\guard\previous.nupkg");
        var package = _t.File(@"kur\packages\yeni.nupkg", 5000);
        var s = GuardState.Load(_folder);
        (s.Pending, s.PendingFile, s.PendingSha256) = ("1.1.0", package, Install.Sha256(package));
        s.Save();
    }

    public void Dispose() => _t.Dispose();

    private void Version(string v) => File.WriteAllText(_t.File(@"kur\current\sq.version"), $"<package><metadata><version>{v}</version></metadata></package>");

    /// <param name="app">Uygulamanın yaptığı: null dönerse askıda kalır.</param>
    private void Run(Func<int, int?> app, bool installs = true)
    {
        var g = new Guard(new Install(Path.Combine(_t.Path, "kur")), _folder)
        {
            ApplyPackage = (p, v) => { _applied.Add(v); if (installs) Version(v); return installs; },
            Start = _ =>
            {
                var code = app(++_starts);
                return Process.Start(new ProcessStartInfo("cmd", code is { } c ? $"/c exit {c}" : "/c ping -n 30 127.0.0.1 >nul") { CreateNoWindow = true, UseShellExecute = false })!;
            },
            Patience = TimeSpan.FromSeconds(2),
        };
        g.Run([]);
    }

    private GuardState State => GuardState.Load(_folder);

    [Fact]
    public void Healthy_update_is_kept()
    {
        Run(_ => { GuardState.MarkHealthy(_folder, "1.1.0"); return 0; });
        Assert.Equal((1, null, null, 0), (_starts, State.Pending, State.Trying, State.Blocked.Count));
        Assert.Equal(["1.1.0"], _applied);
        Assert.False(File.Exists(State.PreviousPackage));
    }

    [Fact]
    public void Two_bad_starts_bring_back_the_old_version_and_data()
    {
        Run(n =>
        {
            if (n <= 2)
            {
                File.WriteAllText(Path.Combine(_t.Path, @"veri\settings.json"), "yeni sürümün yazdığı");
                File.WriteAllText(Path.Combine(_t.Path, @"veri\bytropolis.db-wal"), "yeni günlük");
            }
            return 1;
        });
        Assert.Equal(3, _starts); // iki deneme ve eski sürüm
        Assert.Equal(["1.1.0", "1.0.0"], _applied);
        Assert.Equal("eski ayar", File.ReadAllText(Path.Combine(_t.Path, @"veri\settings.json")));
        Assert.Equal("eski veri", File.ReadAllText(Path.Combine(_t.Path, @"veri\bytropolis.db")));
        Assert.False(File.Exists(Path.Combine(_t.Path, @"veri\bytropolis.db-wal")));
        Assert.Equal(("1.1.0", null), (State.RolledBack, State.Trying));
        Assert.Equal(["1.1.0"], State.Blocked);
        Assert.True(File.Exists(Path.Combine(_t.Path, @"kur\packages\Bytropolis-1.0.0-full.nupkg")), "sonraki güncelleme için paket yok");
    }

    [Fact]
    public void One_bad_start_is_forgiven()
    {
        Run(n => { if (n == 2) GuardState.MarkHealthy(_folder, "1.1.0"); return n == 1 ? 1 : 0; });
        Assert.Equal((2, 0, null), (_starts, State.Blocked.Count, State.Trying));
    }

    [Fact]
    public void Hanging_app_counts_as_a_bad_start()
    {
        Run(n => n <= 2 ? null : 0);
        Assert.Equal(["1.1.0"], State.Blocked);
    }

    [Fact]
    public void Closing_the_window_early_is_not_a_failure()
    {
        Run(_ => { GuardState.MarkClosed(_folder); return 0; });
        Assert.Equal((1, "1.1.0", 0), (_starts, State.Trying, State.FailedStarts));
    }

    [Fact]
    public void Changed_package_is_never_installed()
    {
        File.WriteAllText(_t.Guard(Path.Combine(_t.Path, @"kur\packages\yeni.nupkg")), "başka içerik");
        Run(_ => 0);
        Assert.Empty(_applied);
        Assert.Equal(("hash", null), (State.Problem, State.Pending));
    }

    [Fact]
    public void No_update_without_a_way_back()
    {
        File.Delete(_t.Guard(Path.Combine(_folder, "previous.nupkg")));
        Run(_ => 0);
        Assert.Empty(_applied);
        Assert.Equal("previous", State.Problem);
    }

    [Fact]
    public void Failed_install_keeps_the_old_version()
    {
        Run(_ => 0, installs: false);
        Assert.Equal(("apply", null, 1), (State.Problem, State.Trying, _starts));
        Assert.Equal("1.0.0", new Install(Path.Combine(_t.Path, "kur")).Version);
    }

    [Theory]
    [InlineData("basit", "basit")]
    [InlineData(@"C:\a b\", "\"C:\\a b\\\\\"")]
    [InlineData("a\"b", "\"a\\\"b\"")]
    [InlineData("", "\"\"")]
    public void Arguments_are_quoted(string raw, string expected) => Assert.Equal(expected, Launch.Quote(raw));

    [Fact]
    public void Broken_state_file_means_nothing_is_waiting()
    {
        File.WriteAllBytes(Path.Combine(_folder, "state.txt"), [0, 1, 2, 61, 200, 13, 10, 61]);
        Assert.Null(State.Pending);
    }

    [Fact]
    public void Changelog_section_is_found()
    {
        const string text = "# D\n\n## [Yayımlanmadı]\n### Eklendi\n- yeni\n\n## [0.1.0] - 2026-12-25\n### Eklendi\n- ilk\n";
        Assert.Equal(["### Eklendi", "- ilk"], Bytropolis.Core.Changelog.Section(text, "0.1.0"));
        Assert.Equal(["### Eklendi", "- yeni"], Bytropolis.Core.Changelog.Section(text, "0.2.0"));
    }
}
