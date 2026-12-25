using Bytropolis.Core;
using Bytropolis.Core.Model;

namespace Bytropolis.App.City;

/// <summary>Uygulamanın geri kalanının şehirden öğrendikleri ve tarama bitince yapılanlar.</summary>
public sealed partial class CityController
{
    private void WireChanges() { WireBasket(); WireTwins(); WireTime(); WireReport(); WireClean(); WirePreview(); }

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

    private void ScanCompleted()
    {
        SendTwins();
        TakeSnapshot();
        AwardForHistory();
        WeeklyIfDue();
        _undrawn = 0;
        // Tarama sürerken olanlar şimdi uygulanır.
        Post("live", FlushLive);
    }
}
