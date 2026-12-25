using Bytropolis.Core;
using Bytropolis.Core.Model;

namespace Bytropolis.App.City;

/// <summary>Silme, kopyalar, canlı izleme ve zaman makinesi sonraki aşamalarda buraya bağlanır.</summary>
public sealed partial class CityController
{
    private readonly DiskTree? _past = null;
    private readonly DateTimeOffset? _pastAt = null;

    private void WireChanges() { WireBasket(); WireTwins(); }

    /// <summary>Sahne çalıştı ve ekranda bir şey var: güncelleme bekçisi bu işareti bekler (G9).</summary>
    private void Healthy()
    {
        Shared.GuardState.MarkHealthy(AppPaths.Guard, AppInfo.Version);
        if (Interlocked.Exchange(ref _opened, 1) == 0) Opened?.Invoke();
    }

    private int _opened;
    /// <summary>İlk ekran göründü; bir kez.</summary>
    public event Action? Opened;

    /// <summary>Tarama ya da dosya işlemi sürüyor; uygulama yeniden başlatılmaz (G5).</summary>
    public bool Busy => _scan is not null || Windows.ErrorWindow.FilesMayHaveChanged;

    public void Tell(string key, bool bad = false, params object[] args) => Toast(key, bad, args);

    private void AfterStart() { }
    private void ScanCompleted()
    {
        SendTwins();
        _undrawn = 0;
        // Tarama sürerken olanlar şimdi uygulanır.
        Post("live", FlushLive);
    }
    private void LeavePast() { }
}
