using System.Net;
using Bytropolis.Core;
using Bytropolis.Shared;
using Bytropolis.Storage;
using Microsoft.Extensions.Logging;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace Bytropolis.Updating;

public enum UpdateState { Idle, Checking, UpToDate, Available, Downloading, Ready, Failed, NotInstalled }

/// <param name="Reason">Hata türü: offline, limit, integrity, space, other. Metni arayüz seçer.</param>
public sealed record UpdateStatus(UpdateState State, string? Version = null, int Percent = 0, string? Reason = null);

/// <summary>
/// Sürüm kontrolü ve indirme (G1–G9). Kurulumu kendisi yapmaz: paketi ve geri dönüş için gerekenleri hazırlar,
/// bir sonraki açılışta başlatıcı kurar.
/// </summary>
public sealed class UpdateService : IDisposable
{
    private readonly SettingsStore _settings;
    private readonly ILogger<UpdateService> _log;
    private readonly string _guard;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _one = new(1);

    public UpdateService(SettingsStore settings, ILogger<UpdateService> log) : this(settings, log, AppPaths.Guard) { }

    internal UpdateService(SettingsStore settings, ILogger<UpdateService> log, string guard)
    {
        (_settings, _log, _guard) = (settings, log, guard);
        if (GuardState.Load(guard).Pending is { } p) Status = new(UpdateState.Ready, p);
    }

    public UpdateStatus Status { get; private set; } = new(UpdateState.Idle);
    public event Action<UpdateStatus>? Changed;

    /// <summary>Açılışta ve altı saatte bir (G1, G2). Açılışı bekletmez, hata olursa sessiz kalır.</summary>
    public void Start() => _ = Task.Run(async () =>
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(8), _stop.Token);
            using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
            do { if (_settings.Current.AutoUpdate) await CheckAsync(download: true); }
            while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    });

    /// <summary>Hiç hata atmaz; sonuç <see cref="Status"/> içindedir.</summary>
    public async Task<UpdateStatus> CheckAsync(bool download)
    {
        if (!await _one.WaitAsync(0)) return Status;
        try
        {
            if (Status.State == UpdateState.Ready && GuardState.Load(_guard).Pending is null) Status = new(UpdateState.Idle);
            var ready = Status.State == UpdateState.Ready ? Status : null;
            Set(new(UpdateState.Checking));
            var source = Source();
            var manager = new UpdateManager(source);
            if (!manager.IsInstalled) return Set(new(UpdateState.NotInstalled));
            var found = await manager.CheckForUpdatesAsync();
            _settings.Update(s => s with { LastUpdateCheck = DateTimeOffset.Now });
            var version = found?.TargetFullRelease.Version.ToString();
            if (version is null || version == _settings.Current.SkippedVersion || GuardState.Load(_guard).Blocked.Contains(version))
                return Set(ready ?? new(UpdateState.UpToDate));
            if (ready?.Version == version) return Set(ready);
            if (!download) return Set(new(UpdateState.Available, version));

            Set(new(UpdateState.Downloading, version));
            // Velopack indirirken eski paketleri temizler; geri dönüş paketi ondan önce ayrılır.
            await KeepCurrentPackageAsync(manager, source);
            await manager.DownloadUpdatesAsync(found!, p => { if (p != Status.Percent) Set(new(UpdateState.Downloading, version, p)); }, _stop.Token);
            await PrepareAsync(VelopackLocator.Current, found!.TargetFullRelease, version);
            _log.LogInformation("Sürüm {Version} indirildi, sonraki açılışta kurulacak", version);
            return Set(new(UpdateState.Ready, version));
        }
        catch (Exception e)
        {
            _log.LogWarning(e, "Güncelleme kontrolü tamamlanamadı");
            return Set(new(UpdateState.Failed, Reason: ReasonOf(e)));
        }
        finally { _one.Release(); }
    }

    /// <summary>İndirilen sürüm bir daha önerilmez, hazırsa kurulmaz (G6).</summary>
    public void Skip(string version)
    {
        _settings.Update(s => s with { SkippedVersion = version });
        var state = GuardState.Load(_guard);
        if (state.Pending == version) { state.ClearPending(); state.Save(); }
        Set(new(UpdateState.UpToDate));
    }

    /// <summary>Başlatıcının bıraktığı haber; bir kez okunur.</summary>
    public (string? RolledBack, string? Problem) TakeNews()
    {
        var s = GuardState.Load(_guard);
        var news = (s.RolledBack, s.Problem);
        if (news is (null, null)) return news;
        s.RolledBack = s.Problem = null;
        s.Save();
        return news;
    }

    private IUpdateSource Source()
    {
#if TRIAL_FEED
        if (Environment.GetEnvironmentVariable("BYTROPOLIS_FEED") is { Length: > 0 } folder) return new SimpleFileSource(new DirectoryInfo(folder));
#endif
        return new GithubSource(AppPaths.RepositoryUrl, null, prerelease: _settings.Current.Channel == "beta");
    }

    private async Task KeepCurrentPackageAsync(UpdateManager manager, IUpdateSource source)
    {
        var state = GuardState.Load(_guard);
        var locator = VelopackLocator.Current;
        Directory.CreateDirectory(_guard);
        var current = manager.CurrentVersion!;
        var mine = Directory.EnumerateFiles(locator.PackagesDir!, $"*-{current}-full.nupkg").FirstOrDefault();
        var temp = state.PreviousPackage + ".yeni";
        if (mine is not null) File.Copy(mine, temp, overwrite: true);
        else
        {
            var feed = await source.GetReleaseFeed(locator.Log, manager.AppId, locator.Channel ?? "win", null, null);
            var asset = feed.Assets.FirstOrDefault(a => a.Version == current && a.Type == VelopackAssetType.Full)
                ?? throw new FileNotFoundException("Kurulu sürümün paketi bulunamadı, geri dönüş hazırlanamadı.");
            await source.DownloadReleaseEntry(locator.Log, asset, temp, _ => { }, _stop.Token);
            if (!Install.Sha256(temp).Equals(asset.SHA256, StringComparison.OrdinalIgnoreCase)) throw new Velopack.Exceptions.ChecksumFailedException(temp);
        }
        File.Move(temp, state.PreviousPackage, overwrite: true);
    }

    private async Task PrepareAsync(IVelopackLocator locator, VelopackAsset asset, string version)
    {
        var package = Path.Combine(locator.PackagesDir!, asset.FileName);
        var hash = await Task.Run(() => Install.Sha256(package));
        if (!string.IsNullOrEmpty(asset.SHA256) && !hash.Equals(asset.SHA256, StringComparison.OrdinalIgnoreCase)) throw new Velopack.Exceptions.ChecksumFailedException(package);
        // Yeni paketteki başlatıcı da bozuk olabilir: kurulumu bugünkü, çalıştığı bilinen kopya yapar.
        File.Copy(Path.Combine(locator.AppContentDir!, "Bytropolis.exe"), Path.Combine(_guard, "Bytropolis.exe"), overwrite: true);
        var state = GuardState.Load(_guard);
        (state.Pending, state.PendingFile, state.PendingSha256) = (version, package, hash);
        state.Save();
    }

    private static string ReasonOf(Exception e) => e switch
    {
        Velopack.Exceptions.ChecksumFailedException => "integrity",
        HttpRequestException { StatusCode: HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests } => "limit",
        HttpRequestException or TaskCanceledException or System.Net.Sockets.SocketException => "offline",
        IOException io when (io.HResult & 0xFFFF) is 112 or 39 => "space",
        _ => e.InnerException is { } inner ? ReasonOf(inner) : "other",
    };

    private UpdateStatus Set(UpdateStatus next)
    {
        Status = next;
        Changed?.Invoke(next);
        return next;
    }

    public void Dispose() { _stop.Cancel(); }
}
