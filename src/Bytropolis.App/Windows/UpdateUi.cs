using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Bytropolis.App.City;
using Bytropolis.Core;
using Bytropolis.Storage;
using Bytropolis.Updating;

namespace Bytropolis.App.Windows;

/// <summary>Güncelleme servisinin kullanıcıya görünen yüzü: haberler, yeniden başlatma, Yenilikler kartı.</summary>
public sealed partial class UpdateUi
{
    private readonly UpdateService _service;
    private readonly SettingsStore _settings;
    private readonly CityController _city;
    private readonly Texts _t = Texts.Current;
    private string? _told;

    public UpdateUi(UpdateService service, SettingsStore settings, CityController city)
    {
        (_service, _settings, _city) = (service, settings, city);
        service.Changed += s =>
        {
            if (s.State != UpdateState.Ready || s.Version == _told) return;
            _told = s.Version;
            city.Tell("update.readyToast", args: s.Version!);
        };
        city.Opened += FirstLook;
    }

    /// <summary>Şehir göründükten sonra: geri dönüş haberi ya da bir kez Yenilikler (G9, G12).</summary>
    private void FirstLook()
    {
        _service.Start();
        var (back, problem) = _service.TakeNews();
        var seen = _settings.Current.LastSeenVersion;
        if (seen != AppInfo.Version) _settings.Update(s => s with { LastSeenVersion = AppInfo.Version });
        System.Windows.Application.Current.Dispatcher.BeginInvoke(() =>
        {
            if (back is not null) Say("update.rolledBack", _t.Format("update.rolledBackText", back, AppInfo.Version));
            else if (problem is not null) Say("update.failed", _t["update.problem." + problem]);
            else if (seen is not null && seen != AppInfo.Version) ShowNews();
        });
    }

    private void Say(string title, string text)
    {
        var w = new Window();
        Ui.Dialog(w, _t[title], 460);
        w.Content = Ui.Stack(24, Ui.Heading(_t[title]), Ui.Text(text), Ui.Buttons(Ui.Primary(_t["common.ok"], (_, _) => w.Close())));
        w.ShowDialog();
    }

    public string Describe(UpdateStatus s) => s.State switch
    {
        UpdateState.Checking => _t["update.checking"],
        UpdateState.UpToDate => _t["update.upToDate"],
        UpdateState.Available => _t.Format("update.available", s.Version!),
        UpdateState.Downloading => _t.Format("update.downloading", s.Version!, s.Percent),
        UpdateState.Ready => _t.Format("update.ready", s.Version!),
        UpdateState.Failed => _t["update.couldNot"] + " " + _t["update.reason." + s.Reason],
        UpdateState.NotInstalled => _t["update.notInstalled"],
        _ => "",
    };

    /// <summary>İş sürerken ya da tam ekran bir uygulama açıkken yeniden başlatmaz (G5).</summary>
    public bool Restart(Window owner)
    {
        var why = _city.Busy ? "update.busy" : FullScreen() ? "update.fullScreen" : null;
        if (why is not null) { System.Windows.MessageBox.Show(owner, _t[why], _t["update.restart"], MessageBoxButton.OK, MessageBoxImage.Information); return false; }
        var launcher = Path.Combine(AppContext.BaseDirectory, "Bytropolis.exe");
        if (!File.Exists(launcher)) return false;
        Process.Start(new ProcessStartInfo(launcher) { ArgumentList = { "--after", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture) } })!.Dispose();
        owner.Close();
        var main = (MainWindow)System.Windows.Application.Current.MainWindow;
        main.Quitting = true;
        main.Close();
        return true;
    }

    public void ShowNews()
    {
        var w = new Window();
        Ui.Dialog(w, _t["news.title"], 560);
        var body = Ui.Stack(0);
        foreach (var line in Changelog.Section(ReadChangelog(), AppInfo.Version))
        {
            var text = line.Replace("`", "").Replace("**", "");
            if (text.StartsWith("### ", StringComparison.Ordinal)) body.Children.Add(Ui.Text(text[4..], bold: true));
            else if (text.StartsWith("- ", StringComparison.Ordinal)) body.Children.Add(Ui.Text("•  " + text[2..]));
        }
        w.Content = Ui.Stack(24, Ui.Heading(_t.Format("news.heading", AppInfo.Version)),
            new ScrollViewer { MaxHeight = 420, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body },
            Ui.Buttons(Ui.Primary(_t["common.ok"], (_, _) => w.Close())));
        w.ShowDialog();
    }

    private static string ReadChangelog()
    {
        using var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("CHANGELOG.md")!);
        return r.ReadToEnd();
    }

    private static bool FullScreen() => SHQueryUserNotificationState(out var s) == 0 && s is 2 or 3 or 4;

    [LibraryImport("shell32.dll")]
    private static partial int SHQueryUserNotificationState(out int state);
}
