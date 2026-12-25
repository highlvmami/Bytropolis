using Bytropolis.Core.Model;

namespace Bytropolis.App.City;

/// <summary>Silme, kopyalar, canlı izleme ve zaman makinesi sonraki aşamalarda buraya bağlanır.</summary>
public sealed partial class CityController
{
    private readonly bool _live = false;
    private readonly DiskTree? _past = null;
    private readonly DateTimeOffset? _pastAt = null;

    private void WireChanges() { }
    private void Healthy() { }
    private void AfterStart() { }
    private void ScanCompleted() { }
    private void StopWatching() { }
    private void StopTwins() { }
    private void LeavePast() { }
    private void ClearBasket() { }
    private void ResetBasketFor(DiskTree next) { }
    private void SendBasket() { }
    private void FlushLive() { }
    private static bool InBasket(int id) => false;
    private (bool, string?) MayAdd(DiskTree t, int id) => (false, _t["basket.soon"]);
}
