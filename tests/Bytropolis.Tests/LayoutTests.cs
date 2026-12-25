using Bytropolis.Core;
using Bytropolis.Core.Model;
using Bytropolis.Layout;

namespace Bytropolis.Tests;

public class LayoutTests
{
    private static readonly PlanOptions Options = new() { NowUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc) };

    [Fact]
    public void Same_data_gives_same_city() =>
        Assert.Equal(CityPacket.Write(CityPlanner.Plan(Demo.Create(), Options)), CityPacket.Write(CityPlanner.Plan(Demo.Create(), Options)));

    [Fact]
    public void Buildings_do_not_overlap_and_stay_in_their_district()
    {
        var plan = CityPlanner.Plan(Demo.Create(), Options);
        Assert.True(plan.Buildings.Count > 1000);
        var half = plan.Side / 2 + 0.01f;
        foreach (var b in plan.Buildings)
            Assert.True(b.Rect.X >= -half && b.Rect.Z >= -half && b.Rect.X + b.Rect.W <= half && b.Rect.Z + b.Rect.D <= half);
        var sorted = plan.Buildings.OrderBy(b => b.Rect.X).ToArray();
        for (var i = 0; i < sorted.Length; i++)
            for (var j = i + 1; j < sorted.Length && sorted[j].Rect.X < sorted[i].Rect.X + sorted[i].Rect.W - 1e-3f; j++)
                Assert.False(sorted[j].Rect.Z < sorted[i].Rect.Z + sorted[i].Rect.D - 1e-3f &&
                             sorted[i].Rect.Z < sorted[j].Rect.Z + sorted[j].Rect.D - 1e-3f,
                    $"{sorted[i].Name} ile {sorted[j].Name}");
    }

    [Fact]
    public void Footprint_is_proportional_to_size_in_a_folder()
    {
        var t = new DiskTree("X:");
        foreach (var (n, s) in new[] { ("a", 100L), ("b", 200L), ("c", 700L) })
            t.Add(0, new DiskEntry { Name = n, Logical = s << 20, Allocated = s << 20 });
        var b = CityPlanner.Plan(t, Options).Buildings.ToDictionary(x => x.Name, x => x.Rect.Area);
        Assert.Equal(2, b["b"] / b["a"], 0.01);
        Assert.Equal(7, b["c"] / b["a"], 0.05);
        Assert.True(CityPlanner.HeightOf(2L << 30) > CityPlanner.HeightOf(1L << 30));
    }

    [Fact]
    public void Small_change_moves_almost_nothing()
    {
        var t = Demo.Create();
        var memory = new PlanMemory();
        var before = CityPlanner.Plan(t, Options, memory).Buildings.ToDictionary(b => b.Id);
        var down = t.Find(@"X:\Users\Deniz\Downloads");
        t.Add(down, new DiskEntry { Name = "yeni.zip", Logical = 90 << 20, Allocated = 90 << 20 });
        var after = CityPlanner.Plan(t, Options, memory);
        var moved = after.Buildings.Count(b => before.TryGetValue(b.Id, out var o) &&
            (Math.Abs(o.Rect.X - b.Rect.X) > after.Side * 0.02f || Math.Abs(o.Rect.Z - b.Rect.Z) > after.Side * 0.02f));
        Assert.True(moved < after.Buildings.Count * 0.02, $"{moved} / {after.Buildings.Count} bina yer değiştirdi");
    }

    [Fact]
    public void Large_disk_stays_in_budget_and_loses_no_bytes()
    {
        var t = Demo.CreateLarge(120_000);
        var plan = CityPlanner.Plan(t, Options with { MaxBuildings = 5000 });
        Assert.InRange(plan.Buildings.Count, 1000, 15_000);
        Assert.Equal(t.Allocated(0), plan.Buildings.Sum(b => b.Size));
        Assert.Equal(t.FileCount(0), plan.Buildings.Sum(b => b.Count));
    }

    [Fact]
    public void Apartment_opens_inside_its_own_plot()
    {
        var t = Demo.CreateLarge(60_000);
        var o = Options with { MaxBuildings = 2000 };
        var threshold = CityPlanner.FindThreshold(t, o);
        var home = CityPlanner.Plan(t, o).Buildings.First(b => (b.Flags & CityFlags.Apartment) != 0);
        var inside = CityPlanner.PlanApartment(t, o with { Root = home.Id }, home.Rect, threshold);
        Assert.NotEmpty(inside.Buildings);
        Assert.All(inside.Buildings, b => Assert.True(b.Rect.X >= home.Rect.X - 0.001f && b.Rect.X + b.Rect.W <= home.Rect.X + home.Rect.W + 0.001f));
    }
}
