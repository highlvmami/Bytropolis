using System.Diagnostics;
using System.IO;
using System.Windows;
using Bytropolis.App.Bridge;
using Bytropolis.App.City;
using Bytropolis.Core;
using Bytropolis.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;

namespace Bytropolis.App.Windows;

public partial class MainWindow : Window
{
    private readonly WebBridge _bridge;
    private readonly CityController _city;
    private readonly SettingsStore _settings;
    private readonly ILogger<MainWindow> _log;
    private readonly Texts _t = Texts.Current;
    private readonly Appearance _appearance;
    private int _crashes;
    private readonly System.Windows.Threading.DispatcherTimer _unseen = new();
    private readonly System.Windows.Threading.DispatcherTimer _tidy = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool _resting;

    public void ApplyAppearance() => _appearance.Apply();

    public MainWindow(WebBridge bridge, CityController city, SettingsStore settings, ILogger<MainWindow> log, Appearance appearance)
    {
        (_bridge, _city, _settings, _log, _appearance) = (bridge, city, settings, log, appearance);
        InitializeComponent();
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Bytropolis.App;component/Assets/bytropolis.ico"));
        city.Owner = this;
        city.PrintPdf = path => Dispatcher.InvokeAsync(async () =>
        {
            if (Web.CoreWebView2 is not { } web) return false;
            var s = web.Environment.CreatePrintSettings();
            (s.PageWidth, s.PageHeight, s.ShouldPrintBackgrounds, s.ShouldPrintHeaderAndFooter) = (8.27, 11.69, true, false);
            return await web.PrintToPdfAsync(path, s);
        }).Task.Unwrap();
        ProblemRetry.Click += async (_, _) => await StartAsync();
        Loaded += async (_, _) => await StartAsync();
        city.Settled += () => Dispatcher.InvokeAsync(() => { _tidy.Stop(); _tidy.Start(); });
        _tidy.Tick += async (_, _) => { _tidy.Stop(); await TidyAsync(); };
        StateChanged += (_, _) => Shown();
        IsVisibleChanged += (_, _) => Shown();
        Closing += OnClosing;
        _unseen.Tick += (_, _) => Rest();
    }

    /// <summary>Yollanan her şehir iki tarafta da onlarca MB çöp bırakır. Şehir 3 saniye değişmeyince toplanır; düşük hedef tarayıcıya da toplatır.</summary>
    private async Task TidyAsync()
    {
        await Task.Run(() => GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true));
        if (!IsLoaded || Web.CoreWebView2 is not { } web) return;
        web.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
        await Task.Delay(1500);
        SetTarget();
    }

    private bool InSight => WindowState != WindowState.Minimized && IsVisible;

    private void SetTarget()
    {
        if (IsLoaded && Web.CoreWebView2 is { } web) web.MemoryUsageTargetLevel = InSight ? CoreWebView2MemoryUsageTargetLevel.Normal : CoreWebView2MemoryUsageTargetLevel.Low;
    }

    /// <summary>Pencere görünmüyorsa çizim durur, tarayıcı da önbelleklerini bırakır.</summary>
    private void Shown()
    {
        var on = InSight;
        _city.SetVisible(on);
        SetTarget();
        _unseen.Stop();
        if (!on)
        {
            _unseen.Interval = IsVisible ? TimeSpan.FromMinutes(10) : TimeSpan.FromSeconds(30);
#if DEBUG
            if (Environment.GetEnvironmentVariable("BYTROPOLIS_REST") is { Length: > 0 } s) _unseen.Interval = TimeSpan.FromSeconds(int.Parse(s, System.Globalization.CultureInfo.InvariantCulture));
#endif
            _unseen.Start();
        }
        else if (_resting)
        {
            _resting = false;
            _ = StartAsync();
        }
    }

    /// <summary>Kimse bakmıyorken tarayıcı bütünüyle kapanır; uygulamanın belleğinin çoğu odur (docs/PERFORMANS.md).</summary>
    private void Rest()
    {
        if (Web.CoreWebView2 is null || OwnedWindows.Count > 0 || !_city.CanRest) return;
        _unseen.Stop();
        _city.Rest();
        _bridge.Detach();
        Stage.Children.Remove(Web);
        Web.Dispose();
        Web = new();
        Stage.Children.Insert(0, Web);
        _resting = true;
        _log.LogInformation("Sahne dinlenmeye geçti");
        _ = Task.Run(() => GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true));
    }

    /// <summary>Gerçekten kapanılıyor. Tepsi açıksa pencere kapatmak yalnız gizler.</summary>
    public bool Quitting { get; set; }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!Quitting && _settings.Current.Tray) { e.Cancel = true; Hide(); return; }
        _city.Stop();
        _bridge.Detach();
        Web.Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    public void BringForward(StartOptions? request = null)
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        if (request?.Path is { } p) _city.OpenPath(p);
        else if (request?.Demo == true) _city.OpenDemo();
    }

    private async Task StartAsync()
    {
        Problem.Visibility = Visibility.Collapsed;
        Web.Visibility = Visibility.Visible;
        try
        {
            CoreWebView2Environment.GetAvailableBrowserVersionString();
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowProblem("problem.webview", "problem.webviewText", "problem.webviewAction", () => Open("https://developer.microsoft.com/microsoft-edge/webview2/"));
            return;
        }
        try
        {
            var root = Path.Combine(AppContext.BaseDirectory, "wwwroot");
            // Tarayıcının kendi arka plan istekleri kapalı: uygulama yalnız güncelleme için ağa çıkar.
            var options = new CoreWebView2EnvironmentOptions("--disable-background-networking --disable-component-update --disable-domain-reliability --no-pings --disable-features=msSmartScreenProtection,OptimizationHints")
            {
                AreBrowserExtensionsEnabled = false, IsCustomCrashReportingEnabled = true,
            };
#if DEBUG
            if (Environment.GetEnvironmentVariable("BYTROPOLIS_DEBUG_PORT") is { Length: > 0 } port) options.AdditionalBrowserArguments += " --remote-debugging-port=" + int.Parse(port, System.Globalization.CultureInfo.InvariantCulture);
#endif
            Mark("pencere");
            var environment = await CoreWebView2Environment.CreateAsync(null, AppPaths.Browser, options);
            for (var tries = 0; ; tries++)
            {
                try { await Web.EnsureCoreWebView2Async(environment); break; }
                // Yeniden başlatmada önceki kopyanın tarayıcı süreçleri klasörü bir süre bırakmayabilir.
                catch (System.Runtime.InteropServices.COMException e) when (e.HResult == unchecked((int)0x800700AA) && tries < 20) { await Task.Delay(500); }
            }
            Mark("tarayıcı");
            var web = Web.CoreWebView2;
            Harden(web, root);
            _bridge.Attach(web);
            _city.Wire();
            web.Navigate($"https://{WebBridge.Host}/index.html");
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Sahne açılamadı");
            ShowProblem("problem.scene", "problem.sceneText", "error.copy", () => System.Windows.Clipboard.SetText(ErrorWindow.Report(e)));
        }
    }

    private void Mark(string step) => _log.LogInformation("Açılış: {Step} {Ms:0} ms", step, (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds);

    private void Harden(CoreWebView2 web, string root)
    {
        web.SetVirtualHostNameToFolderMapping(WebBridge.Host, root, CoreWebView2HostResourceAccessKind.Deny);
        var s = web.Settings;
#if !DEBUG
        s.AreDevToolsEnabled = false;
#endif
        s.AreDefaultContextMenusEnabled = false;
        s.AreBrowserAcceleratorKeysEnabled = false;
        s.IsStatusBarEnabled = false;
        s.IsZoomControlEnabled = false;
        s.IsPinchZoomEnabled = false;
        s.IsSwipeNavigationEnabled = false;
        s.IsPasswordAutosaveEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        s.IsReputationCheckingRequired = false;
        s.AreHostObjectsAllowed = false;
        web.NavigationStarting += (_, e) => e.Cancel |= !IsOurs(e.Uri);
        web.FrameNavigationStarting += (_, e) => e.Cancel |= !IsOurs(e.Uri);
        web.NewWindowRequested += (_, e) => e.Handled = true;
        web.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        web.DownloadStarting += (_, e) => e.Cancel = true;
        web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        web.WebResourceRequested += (_, e) =>
        {
            if (!IsOurs(e.Request.Uri) && !e.Request.Uri.StartsWith("blob:", StringComparison.Ordinal) && !e.Request.Uri.StartsWith("data:", StringComparison.Ordinal))
                e.Response = web.Environment.CreateWebResourceResponse(null, 403, "Kapali", "");
        };
        web.ProcessFailed += (_, e) =>
        {
            _log.LogError("Sahne süreci durdu: {Kind}", e.ProcessFailedKind);
            if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive && ++_crashes <= 3) web.Reload();
            else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) ShowProblem("problem.scene", "problem.sceneText", null, null);
        };
    }

    private static bool IsOurs(string uri) => Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme == "https" && u.Host == WebBridge.Host;

    private void ShowProblem(string title, string text, string? action, Action? run)
    {
        Web.Visibility = Visibility.Collapsed;
        Problem.Visibility = Visibility.Visible;
        ProblemTitle.Text = _t[title];
        ProblemText.Text = _t[text];
        ProblemRetry.Content = _t["problem.retry"];
        ProblemAction.Visibility = action is null ? Visibility.Collapsed : Visibility.Visible;
        if (action is null) return;
        ProblemAction.Content = _t[action];
        ProblemAction.Click += (_, _) => run!();
    }

    private static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
}
