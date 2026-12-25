using System.Windows.Forms;
using Bytropolis.Core;
using Bytropolis.Storage;

namespace Bytropolis.App.Windows;

/// <summary>Tepsi simgesi (A8). Açıkken pencereyi kapatmak uygulamayı kapatmaz, gizler.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly MainWindow _window;
    private readonly SettingsStore _settings;
    private NotifyIcon? _icon;
    private bool _told;

    public TrayIcon(MainWindow window, SettingsStore settings, City.CityController city)
    {
        (_window, _settings) = (window, settings);
        settings.Changed += _ => window.Dispatcher.BeginInvoke(Refresh);
        window.IsVisibleChanged += (_, _) =>
        {
            if (window.IsVisible || window.Quitting || _icon is null || _told) return;
            _told = true;
            _icon.ShowBalloonTip(5000, "Bytropolis", Texts.Current["tray.hidden"], ToolTipIcon.None);
        };
        city.Alert += text => window.Dispatcher.BeginInvoke(() => Say(text));
        Refresh();
    }

    /// <summary>Pencere görünmüyorken Windows bildirimi. Tepsi kapalıysa simge yalnız bildirim süresince durur.</summary>
    private async void Say(string text)
    {
        if (_icon is not null) { _icon.ShowBalloonTip(10000, "Bytropolis", text, ToolTipIcon.Warning); return; }
        using var brief = NewIcon();
        brief.ShowBalloonTip(10000, "Bytropolis", text, ToolTipIcon.Warning);
        await Task.Delay(15000);
        brief.Visible = false;
    }

    private NotifyIcon NewIcon()
    {
        using var s = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Bytropolis.App;component/Assets/bytropolis.ico")).Stream;
        var icon = new NotifyIcon { Icon = new System.Drawing.Icon(s, SystemInformation.SmallIconSize), Text = "Bytropolis", Visible = true };
        icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) _window.BringForward(); };
        icon.BalloonTipClicked += (_, _) => _window.BringForward();
        return icon;
    }

    private void Refresh()
    {
        if (!_settings.Current.Tray)
        {
            Dispose();
            // Tepsi, pencere gizliyken kapatılırsa uygulamaya ulaşmanın yolu kalmazdı.
            if (_window.IsLoaded && !_window.IsVisible && !_window.Quitting) _window.BringForward();
            return;
        }
        var t = Texts.Current;
        _icon ??= NewIcon();
        _icon.ContextMenuStrip?.Dispose();
        _icon.ContextMenuStrip = new();
        _icon.ContextMenuStrip.Items.Add(t["tray.open"], null, (_, _) => _window.BringForward());
        _icon.ContextMenuStrip.Items.Add(t["tray.quit"], null, (_, _) => { _window.Quitting = true; _window.Close(); });
    }

    public void Dispose()
    {
        if (_icon is null) return;
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _icon = null;
    }
}
