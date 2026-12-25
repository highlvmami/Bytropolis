using Bytropolis.Core;
using Bytropolis.Core.Model;
using Bytropolis.Layout;
using Bytropolis.Storage;

namespace Bytropolis.Tests;

public sealed class TimeTests : IDisposable
{
    private const long MB = 1 << 20;
    private readonly TempFolder _t = new();
    private readonly SnapshotStore _store;
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 0, TimeSpan.FromHours(3));

    public TimeTests() => _store = new(new Database(_t.Path + @"\db.sqlite"));
    public void Dispose() => _t.Dispose();

    private static int File(DiskTree t, int p, string name, long size) => t.Add(p, new() { Name = name, Logical = size, Allocated = size, Modified = Now.UtcTicks });
    private static int Dir(DiskTree t, int p, string name) => t.Add(p, new() { Name = name, Flags = NodeFlags.Directory });

    [Fact]
    public void Snapshot_keeps_totals_and_big_files_only()
    {
        var tree = Demo.Create();
        var id = _store.Save(tree, Now, 5, 10, 10 * MB);
        var back = _store.Load(id)!;
        Assert.Equal((tree.Allocated(0), tree.Logical(0), tree.FileCount(0)), (back.Allocated(0), back.Logical(0), back.FileCount(0)));
        foreach (var n in back.Walk(0).Where(n => n > 0 && !back.Has(n, NodeFlags.Rest)))
        {
            var now = tree.Find(back.PathOf(n));
            Assert.Equal((tree.Allocated(now), tree.FileCount(now)), (back.Allocated(n), back.FileCount(n)));
        }
        Assert.True(back.Count < tree.Count);
        Assert.DoesNotContain(back.Walk(0), n => !back.IsDirectory(n) && !back.Has(n, NodeFlags.Rest) && back.Allocated(n) < 10 * MB);
        var s = Assert.Single(_store.List(@"x:\"));
        Assert.Equal((id, Now, 5L, 10L), (s.Id, s.At, s.Used, s.Total));
        var plan = CityPlanner.Plan(back, new());
        Assert.Equal(back.Allocated(0), plan.Buildings.Sum(b => b.Size));
        Assert.Equal(back.FileCount(0), plan.Buildings.Sum(b => b.Count));
    }

    [Fact]
    public void Old_snapshots_become_daily_then_weekly_then_monthly()
    {
        var tree = Demo.Create();
        for (var d = 0; d < 400; d++) for (var k = 0; k < 2; k++) _store.Save(tree, Now.AddDays(-d).AddHours(-k), 1, 2, 500 * MB);
        _store.Thin(Now, long.MaxValue);
        var ages = _store.List("X:").Select(s => (int)(Now - s.At).TotalDays).ToList();
        Assert.Equal(2 + 30, ages.Count(a => a <= 30));
        Assert.InRange(ages.Count(a => a is > 30 and <= 212), 26, 28);
        Assert.InRange(ages.Count(a => a > 212), 6, 8);
        var before = ages.Count;
        _store.Thin(Now, long.MaxValue);
        Assert.Equal(before, _store.List("X:").Count);

        var one = _store.List("X:")[0].Bytes;
        _store.Thin(Now, one * 5);
        var left = _store.List("X:");
        Assert.InRange(left.Count, 4, 5);
        Assert.Equal(Now, left[^1].At);
        _store.Thin(Now, 0);
        Assert.Equal(Now, Assert.Single(_store.List("X:")).At);
    }

    [Fact]
    public void Growth_adds_up_and_points_at_the_cause()
    {
        DiskTree Make(bool later)
        {
            var t = new DiskTree("X:");
            int a = Dir(t, 0, "Kullanıcılar"), b = Dir(t, a, "Deniz"), v = Dir(t, b, "Videolar"), i = Dir(t, b, "İndirilenler"), k = Dir(t, 0, "Küçükler");
            File(t, v, "eski.mp4", 900 * MB);
            if (later) File(t, v, "yeni.mp4", 4000 * MB); else File(t, i, "silinen.iso", 3000 * MB);
            File(t, i, "log.txt", (later ? 40 : 20) * MB);
            for (var n = 0; n < 100; n++) File(t, k, $"{n}.txt", later ? 2 * MB : MB);
            return t;
        }
        DiskTree now = Make(true), then = SnapshotStore.Unpack(SnapshotStore.Pack(Make(false), 10 * MB))!;
        var g = Growth.Compare(now, then, 10 * MB);
        Assert.Equal(4000 * MB + 20 * MB + 100 * MB, g.Built);
        Assert.Equal(3000 * MB, g.Demolished);
        Assert.Equal(now.Allocated(0) - then.Allocated(0), g.Of(0));
        Assert.Equal(100 * MB, g.Of(now.Find(@"X:\Küçükler")));
        var top = g.Top(10, 30 * MB);
        Assert.Equal([@"X:\Kullanıcılar\Deniz\Videolar\yeni.mp4", @"X:\Kullanıcılar\Deniz\İndirilenler\silinen.iso", @"X:\Küçükler"], top.Select(r => r.Path));
        Assert.Equal([4000 * MB, -3000 * MB, 100 * MB], top.Select(r => r.Delta));
        Assert.Equal(-1, top[1].Id);
    }

    [Fact]
    public void Forecast_needs_enough_history()
    {
        static (DateTimeOffset, long) P(int daysAgo, long used) => (Now.AddDays(-daysAgo), used);
        Assert.Null(Forecast.DaysUntilFull([P(3, 10), P(2, 20), P(1, 30), P(0, 40)], 100, Now));
        Assert.Null(Forecast.DaysUntilFull([P(30, 10), P(0, 40)], 100, Now));
        Assert.Equal(60, Forecast.DaysUntilFull([P(30, 10_000), P(20, 20_000), P(10, 30_000), P(0, 40_000)], 100_000, Now));
        Assert.Equal(Forecast.Never, Forecast.DaysUntilFull([P(30, 40), P(20, 30), P(10, 20), P(0, 10)], 100, Now));
        Assert.Null(Forecast.DaysUntilFull([P(400, 1), P(300, 2), P(200, 3), P(0, 4)], 100, Now));
    }
}
