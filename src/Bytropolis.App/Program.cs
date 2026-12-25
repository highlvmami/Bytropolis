using System.IO;
using System.Windows;
using System.Windows.Threading;
using Bytropolis.App.Bridge;
using Bytropolis.App.City;
using Bytropolis.App.Windows;
using Bytropolis.Core;
using Bytropolis.Core.Rules;
using Bytropolis.Operations;
using Bytropolis.Storage;
using Bytropolis.Updating;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;

namespace Bytropolis.App;

public static class Program
{
    public static IServiceProvider Services { get; private set; } = null!;

    [STAThread]
    public static int Main(string[] args)
    {
        var start = StartOptions.Parse(args);
        using var single = new SingleInstance(start);
        if (!single.IsFirst) return 0;
        // İndirilen sürümü Velopack değil bekçi kurar; geri dönüş ancak böyle güvence altında (K-02).
        Velopack.VelopackApp.Build().SetAutoApplyOnStartup(false).Run();

        Directory.CreateDirectory(AppPaths.Logs);
        Log.Logger = new LoggerConfiguration()
            .Enrich.With<MaskEnricher>()
            .WriteTo.File(Path.Combine(AppPaths.Logs, "bytropolis-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7,
                fileSizeLimitBytes: 5_000_000, rollOnFileSizeLimit: true, formatProvider: System.Globalization.CultureInfo.InvariantCulture,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{MaskedException}")
            .CreateLogger();

        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSerilog();
        builder.Services
            .AddSingleton(start)
            .AddSingleton(Texts.Current)
            .AddSingleton(_ => new SettingsStore())
            .AddSingleton(_ => new TreeCache())
            .AddSingleton(_ => KnownLocations.FromSystem())
            .AddSingleton<FolderRules>()
            .AddSingleton<AppOwner>()
            .AddSingleton(_ => new Database())
            .AddSingleton<ChangeLog>()
            .AddSingleton<HashCache>()
            .AddSingleton<SnapshotStore>()
            .AddSingleton<WebBridge>()
            .AddSingleton<Appearance>()
            .AddSingleton<CityController>()
            .AddSingleton<UpdateService>()
            .AddSingleton<UpdateUi>()
            .AddSingleton<MainWindow>()
            .AddSingleton<TrayIcon>();
        using var host = builder.Build();
        Services = host.Services;

        var app = new App();
        app.InitializeComponent();
#if DEBUG
        // Görünmeyen masaüstünde alınan ekran görüntüleri ancak böyle dolu çıkar.
        if (Environment.GetEnvironmentVariable("BYTROPOLIS_DEBUG_PORT") is { Length: > 0 }) System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        // Hata ekranını denemek için.
        if (Environment.GetEnvironmentVariable("BYTROPOLIS_DEBUG_CRASH") is { Length: > 0 })
            app.Dispatcher.BeginInvoke(() => throw new InvalidOperationException(@"Deneme hatası: C:\Users\" + Environment.UserName + @"\Belgeler\gizli.docx açılamadı"), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
#endif
        app.DispatcherUnhandledException += (_, e) => { e.Handled = true; Crash(e.Exception); };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Fatal(e.ExceptionObject as Exception, "Yakalanmamış hata");
        TaskScheduler.UnobservedTaskException += (_, e) => { Log.Error(e.Exception, "Gözlenmemiş görev hatası"); e.SetObserved(); };

        var settings = host.Services.GetRequiredService<SettingsStore>();
        Texts.Current.Use(settings.Current.Language);
        host.Services.GetRequiredService<Appearance>().Apply();
        Log.Information("Bytropolis {Version} açıldı", AppInfo.Version);

        var window = host.Services.GetRequiredService<MainWindow>();
        _ = host.Services.GetRequiredService<UpdateUi>();
        if (new Shared.Install(Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd('\\'))!) is { Exists: true } install) Shared.Integration.OwnUninstall(install.Root);
        single.Listen(o => app.Dispatcher.BeginInvoke(() => window.BringForward(o)));
        app.MainWindow = window;
        app.SessionEnding += (_, _) => window.Quitting = true;
        using var tray = host.Services.GetRequiredService<TrayIcon>();
        // Windows ile başlarken tepside bekler. Tepsi kapalıysa simge durumunda açılır, sessizce kaybolmaz.
        // Görünmeyen pencere çizim yapmaz; bekçi bunu bozuk açılış saymasın.
        if (start.Hidden) Shared.GuardState.MarkHealthy(AppPaths.Guard, AppInfo.Version);
        if (!start.Hidden || !settings.Current.Tray)
        {
            if (start.Hidden) window.WindowState = System.Windows.WindowState.Minimized;
            window.Show();
        }
        var code = app.Run();
        // Şehir görünmeden kullanıcı kapattıysa bu bozuk açılış sayılmaz.
        Shared.GuardState.MarkClosed(AppPaths.Guard);
        Log.CloseAndFlush();
        return code;
    }

    private static bool _showing;

    /// <summary>Beklenmeyen hata: ne olduğunu ve dosyalara dokunulup dokunulmadığını söyler, uygulamayı ayakta tutar.</summary>
    public static void Crash(Exception e)
    {
        Log.Error(e, "Beklenmeyen hata");
        if (_showing) return;
        _showing = true;
        try { new ErrorWindow(e).ShowDialog(); }
        finally { _showing = false; }
    }
}

public static class AppInfo
{
    public static string Version { get; } = typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
}

public sealed record StartOptions(bool Demo, string? Path, bool Hidden, int Large = 0)
{
    public static StartOptions Parse(string[] args)
    {
        string? path = null;
        var large = 0;
        for (var i = 0; i < args.Length; i++)
            if (args[i] == "--open" && i + 1 < args.Length) path = args[i + 1].Trim('"');
            else if (args[i] == "--large" && i + 1 < args.Length && int.TryParse(args[i + 1], out var n)) large = Math.Clamp(n, 1000, 5_000_000);
        return new(args.Contains("--demo") || large > 0, path, args.Contains("--tray"), large);
    }
}

/// <summary>Loglardaki yolları ve kullanıcı adını maskeler.</summary>
internal sealed class MaskEnricher : Serilog.Core.ILogEventEnricher
{
    public void Enrich(Serilog.Events.LogEvent e, Serilog.Core.ILogEventPropertyFactory f)
    {
        e.AddOrUpdateProperty(f.CreateProperty("MaskedException", e.Exception is null ? "" : PathMask.Text(e.Exception.ToString()) + Environment.NewLine));
        foreach (var (k, v) in e.Properties.ToList())
            if (v is Serilog.Events.ScalarValue { Value: string s } && k != "MaskedException") e.AddOrUpdateProperty(f.CreateProperty(k, PathMask.Text(s)));
    }
}
