using System.Text;
using Bytropolis.Core.Model;
using Bytropolis.Core.Rules;
using Bytropolis.Operations;
using Bytropolis.Scanning;

namespace Bytropolis.Tests;

/// <summary>
/// Silme, geri alma ve taşıma (D1–D12). Yalnız testin kendi geçici klasöründeki dosyalar Geri Dönüşüm Kutusu'na gider
/// ve test sonunda kutudan geri alınıp o klasörle birlikte kaldırılır.
/// </summary>
public sealed class ChangeTests : IDisposable
{
    private readonly TempFolder _t = new();
    private readonly List<ItemResult> _binned = [];
    private readonly FileChanger _changer;
    private readonly ProtectionPolicy _policy;

    public ChangeTests()
    {
        var at = FindTests.Places with { Windows = _t.Dir("Sistem"), Temp = @"Z:\yok" };
        _policy = new(at, new FolderRules(at));
        _changer = new(() => _policy);
    }

    public void Dispose()
    {
        foreach (var r in _binned.Where(r => r.BinPath is not null && Path.Exists(r.BinPath)))
        {
            _t.Guard(r.Target.Path);
            _changer.RestoreAsync([r], default).GetAwaiter().GetResult();
        }
        _t.Dispose();
    }

    /// <summary>Testin klasörünü tarar ve kaydı taramada görüldüğü haliyle verir. Yol dışarıdaysa test patlar.</summary>
    private ChangeTarget Target(string path)
    {
        _t.Guard(path);
        var scan = new ScanSession(new() { Path = _t.Path });
        scan.RunAsync().GetAwaiter().GetResult();
        var id = scan.Tree.Find(path);
        Assert.True(id > 0, "taramada yok");
        return ChangeTarget.From(scan.Tree, id);
    }

    private static IReadOnlyList<ItemResult> Wait(Task<IReadOnlyList<ItemResult>> work) => work.GetAwaiter().GetResult();

    private ItemResult Recycle(ChangeTarget t) => Recycle([t])[0];

    private IReadOnlyList<ItemResult> Recycle(IReadOnlyList<ChangeTarget> targets)
    {
        foreach (var t in targets) _t.Guard(t.Path);
        var r = _changer.RecycleAsync(targets, (_, _) => { }, default).GetAwaiter().GetResult();
        _binned.AddRange(r);
        return r;
    }

    [Theory]
    [InlineData("a.txt")]
    [InlineData("çok özel 🏙️ ad.bin")]
    [InlineData("Kısa gün.tar.gz")]
    public void File_goes_to_the_bin_and_comes_back(string name)
    {
        var p = _t.File(name, 5000, 7);
        var r = Recycle(Target(p));
        Assert.Equal((Outcome.Done, false), (r.Outcome, File.Exists(p)));
        Assert.True(File.Exists(r.BinPath));
        Assert.Equal(Outcome.Done, Wait(_changer.RestoreAsync([r], default))[0].Outcome);
        Assert.Equal(5000, File.ReadAllBytes(p).Count(b => b == 7));
        Assert.False(File.Exists(r.BinPath));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(r.BinPath)!, "$I" + Path.GetFileName(r.BinPath)![2..])), "kutuda sahipsiz kayıt kaldı");
    }

    [Fact]
    public void Folder_goes_to_the_bin_and_comes_back_whole()
    {
        _t.File(@"proje\src\a.cs", 100);
        _t.File(@"proje\b.txt", 200);
        var r = Recycle(Target(_t.Path + @"\proje"));
        Assert.Equal((Outcome.Done, false), (r.Outcome, Directory.Exists(_t.Path + @"\proje")));
        Assert.Equal(Outcome.Done, Wait(_changer.RestoreAsync([r], default))[0].Outcome);
        Assert.Equal(100, new FileInfo(_t.Path + @"\proje\src\a.cs").Length);
    }

    [Fact]
    public void Undo_never_overwrites()
    {
        var p = _t.File("a.txt", 10, 1);
        var r = Recycle(Target(p));
        _t.File("a.txt", 20, 2);
        Assert.Equal(Outcome.Exists, Wait(_changer.RestoreAsync([r], default))[0].Outcome);
        Assert.Equal(20, new FileInfo(p).Length);
        File.Delete(_t.Guard(p));
    }

    [Fact]
    public void Undo_accepts_only_bin_paths()
    {
        var other = _t.File("baska.txt");
        var t = new ChangeTarget(_t.Path + @"\yeni.txt", false, 1, 1, 0, 1, 0, 0);
        Assert.Equal(Outcome.Forbidden, Wait(_changer.RestoreAsync([new(t, Outcome.Done, BinPath: other)], default))[0].Outcome);
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void File_changed_after_the_scan_is_skipped()
    {
        var p = _t.File("a.txt", 100);
        var t = Target(p);
        File.AppendAllText(p, "yeni");
        Assert.Equal((Outcome.Changed, true), (Recycle(t).Outcome, File.Exists(p)));
    }

    [Fact]
    public void Another_file_with_the_same_name_size_and_date_is_skipped()
    {
        var p = _t.File("a.txt", 100);
        var t = Target(p);
        var time = File.GetLastWriteTimeUtc(p);
        File.Move(p, _t.Path + @"\eski.txt");
        _t.File("a.txt", 100, 9);
        File.SetLastWriteTimeUtc(p, time);
        Assert.Equal((Outcome.Changed, true), (Recycle(t).Outcome, File.Exists(p)));
    }

    [Theory]
    [InlineData(@"proje\yeni.txt")]
    [InlineData(@"proje\derin\klasor\yeni.txt")]
    public void Folder_with_something_new_inside_is_skipped(string added)
    {
        _t.File(@"proje\a.txt");
        var t = Target(_t.Path + @"\proje");
        _t.File(added);
        Assert.Equal((Outcome.Changed, true), (Recycle(t).Outcome, File.Exists(_t.Path + @"\proje\a.txt")));
    }

    [Fact]
    public void Locked_file_stays_and_the_rest_goes()
    {
        var a = _t.File("a.txt");
        var b = _t.File("b.txt");
        var c = _t.File("c.txt");
        ChangeTarget[] all = [Target(a), Target(b), Target(c)];
        IReadOnlyList<ItemResult> r;
        using (new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.None)) r = Recycle(all);
        Assert.Equal([Outcome.Done, Outcome.InUse, Outcome.Done], r.Select(x => x.Outcome));
        Assert.True(File.Exists(b));
    }

    [Fact]
    public void Protected_place_is_refused_even_without_the_ui()
    {
        var p = _t.File(@"Sistem\a.dll");
        _t.Link("/J", "kapi", _t.Path + @"\Sistem");
        Assert.Equal(Outcome.Forbidden, Recycle(Target(p)).Outcome);
        Assert.Equal(Outcome.Forbidden, Recycle(Target(p) with { Path = _t.Path + @"\kapi\a.dll" }).Outcome);
        Assert.True(File.Exists(p));
    }

    [Fact]
    public void Nested_windows_copy_is_refused()
    {
        _t.File(@"yedek\disk\Windows\System32\ntoskrnl.exe");
        Assert.Equal(Outcome.Forbidden, Recycle(Target(_t.Path + @"\yedek")).Outcome);
    }

    [Theory]
    [InlineData("bin.off")]
    [InlineData("bin.unknown")]
    [InlineData("bin.tooBig")]
    public void Nothing_happens_when_the_bin_is_not_certain(string why)
    {
        var p = _t.File("a.txt");
        _changer.BinCheck = (_, _) => why;
        var r = Recycle(Target(p));
        Assert.Equal((Outcome.NoBin, why, true), (r.Outcome, r.Reason, File.Exists(p)));
    }

    [Fact]
    public void File_lost_without_the_bin_is_reported_as_such()
    {
        var p = _t.File("a.txt");
        _changer.Send = path => { File.Delete(_t.Guard(path)); return new(0, null, false); };
        Assert.Equal(Outcome.NotRecycled, Recycle(Target(p)).Outcome);
    }

    [Fact]
    public void Drive_without_a_bin_is_refused()
    {
        Assert.Equal("bin.drive", RecycleBin.Check(@"\\sunucu\pay\a", 1));
        Assert.Equal("bin.tooBig", RecycleBin.Check(_t.Path, long.MaxValue / 4));
        Assert.Null(RecycleBin.Check(_t.Path, 1));
    }

    [Fact]
    public void Keep_rule_is_asked_with_the_whole_batch()
    {
        var a = Target(_t.File("a.txt"));
        var rule = new Rule();
        var changer = new FileChanger(() => _policy, rule);
        var r = Wait(changer.RecycleAsync([a], (_, _) => { }, default));
        Assert.Equal((Outcome.LastCopy, true), (r[0].Outcome, File.Exists(a.Path)));
        Assert.Equal([a.Path], rule.Seen);
    }

    private sealed class Rule : IKeepRule
    {
        public IReadOnlyList<string>? Seen;
        public string? Refuse(ChangeTarget target, IReadOnlyList<string> batch, bool final) { Seen = batch; return "twins.lastCopy"; }
    }

    [Fact]
    public void Canceled_batch_leaves_the_rest()
    {
        var a = Target(_t.File("a.txt"));
        var b = Target(_t.File("b.txt"));
        using var stop = new CancellationTokenSource();
        var r = Wait(_changer.RecycleAsync([a, b], (_, _) => stop.Cancel(), stop.Token));
        _binned.AddRange(r);
        Assert.Equal([Outcome.Done, Outcome.Canceled], r.Select(x => x.Outcome));
        Assert.True(File.Exists(b.Path));
    }

    // Başka sürücü her bilgisayarda yok: kopyala-doğrula-gönder akışı aynı sürücüde sınanır.
    [Fact]
    public void Move_copies_verifies_and_then_recycles()
    {
        _t.File(@"proje\alt\a.bin", 300_000, 5);
        File.SetLastWriteTimeUtc(_t.File(@"proje\b.txt"), new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        var t = Target(_t.Path + @"\proje");
        var target = _t.Guard(_t.Dir("hedef") + @"\proje");
        ItemResult? r = null;
        var sta = new Thread(() => r = _changer.CopyVerifyDiscard(t, target, FolderFacts.Of(t.Path), _ => { }, default));
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        _binned.Add(r!);
        Assert.Equal((Outcome.Done, target), (r!.Outcome, r.NewPath));
        Assert.Equal(300_000, File.ReadAllBytes(target + @"\alt\a.bin").Count(b => b == 5));
        Assert.Equal(2020, File.GetLastWriteTimeUtc(target + @"\b.txt").Year);
        Assert.False(Directory.Exists(_t.Path + @"\proje"));
        Directory.Delete(_t.Guard(target), true);
    }

    [Fact]
    public void Move_does_not_overwrite_and_does_not_stay_on_the_same_drive()
    {
        var p = _t.File("a.txt", 10);
        _t.File(@"hedef\a.txt", 20);
        var t = Target(p);
        Assert.Equal(Outcome.Exists, _changer.CopyVerifyDiscard(t, _t.Path + @"\hedef\a.txt", null, _ => { }, default).Outcome);
        var r = Wait(_changer.MoveAsync([t], _t.Dir("bos"), (_, _) => { }, _ => { }, default))[0];
        Assert.Equal((Outcome.Failed, "move.sameDrive"), (r.Outcome, r.Reason));
        Assert.True(File.Exists(p));
    }

    [Fact]
    public void Canceled_move_leaves_no_half_copy()
    {
        var t = Target(_t.File("a.bin", 2_000_000));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Equal(Outcome.Canceled, _changer.CopyVerifyDiscard(t, _t.Dir("hedef") + @"\a.bin", null, _ => { }, stop.Token).Outcome);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_t.Path + @"\hedef"));
        Assert.True(File.Exists(t.Path));
    }

    [Fact]
    public void Alternate_streams_travel_with_the_move()
    {
        var p = _t.File("a.txt", 10);
        File.WriteAllText(p + ":not", "ek bilgi", Encoding.UTF8);
        var t = Target(p);
        ItemResult? r = null;
        var sta = new Thread(() => r = _changer.CopyVerifyDiscard(t, _t.Dir("hedef") + @"\a.txt", null, _ => { }, default));
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        _binned.Add(r!);
        Assert.Equal("ek bilgi", File.ReadAllText(_t.Path + @"\hedef\a.txt:not"));
        File.Delete(_t.Guard(_t.Path + @"\hedef\a.txt"));
    }
}
