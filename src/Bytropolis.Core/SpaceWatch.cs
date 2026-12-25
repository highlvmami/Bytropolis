namespace Bytropolis.Core;

/// <summary>Boş alan sınırın altına inince bir kez haber verir (A1); alan yeniden açılmadan ikinci kez söylemez.</summary>
public sealed class SpaceWatch
{
    private readonly HashSet<string> _told = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<(string Drive, long Free)> Check(IEnumerable<(string Drive, long Free, long Total)> drives, long limit)
    {
        if (limit <= 0) { _told.Clear(); return []; }
        var low = new List<(string, long)>();
        foreach (var (drive, free, total) in drives)
        {
            // Kurtarma bölümü gibi küçük birimler hep sınırın altındadır.
            if (total < limit * 4) continue;
            if (free >= limit * 1.2) _told.Remove(drive);
            else if (free < limit && _told.Add(drive)) low.Add((drive, free));
        }
        return low;
    }
}
