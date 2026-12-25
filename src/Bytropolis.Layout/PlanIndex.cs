using Bytropolis.Core.Model;

namespace Bytropolis.Layout;

/// <summary>Ağaçtaki düğümün sahnede hangi binada göründüğünü bulur.</summary>
public sealed class PlanIndex
{
    private readonly Dictionary<int, int> _single = [];
    private readonly Dictionary<int, int> _apartment = [];
    private readonly List<Building> _buildings = [];

    public PlanIndex(CityPlan plan)
    {
        Plan = plan;
        Add(plan.Buildings);
    }

    public CityPlan Plan { get; }
    public IReadOnlyList<Building> Buildings => _buildings;

    /// <summary>Açılan apartmanın daireleri listenin sonuna eklenir. Sahne de aynı sırayı kullanır.</summary>
    public void Add(IReadOnlyList<Building> more)
    {
        foreach (var b in more)
        {
            var map = (b.Flags & CityFlags.Apartment) != 0 ? _apartment : _single;
            map[b.Id] = _buildings.Count;
            _buildings.Add(b);
        }
    }

    /// <summary>Düğümü içeren bina. Bulunamazsa -1.</summary>
    public int Find(DiskTree tree, int id)
    {
        for (var n = id; n >= 0; n = tree.Parent(n))
        {
            if (_single.TryGetValue(n, out var i)) return i;
            if (tree.Parent(n) is var p and >= 0 && _apartment.TryGetValue(p, out i)) return i;
        }
        return -1;
    }

    /// <summary>Düğüm sahnede kendi başına duruyor mu?</summary>
    public bool IsOwn(int building, int id) => building >= 0 && _buildings[building].Id == id && (_buildings[building].Flags & CityFlags.Apartment) == 0;
}
