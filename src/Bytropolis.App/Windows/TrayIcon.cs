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

    public TrayIcon(MainWindow window, SettingsStore settings)
    {
        (_window, _settings) = (window, settings);
        settings.Changed += _ => window.Dispatcher.BeginInvoke(Refresh);
        window.IsVisibleChanged += (_, _) =>
        {
            if (window.IsVisible || window.Quitting || _icon is null || _told) return;
            _told = true;
            _icon.ShowBalloonTip(5000, "Bytropolis", Texts.Current["tray.hidden"], ToolTipIcon.None);
        };
        Refresh();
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
        if (_icon is null)
        {
            using var s = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Bytropolis.App;component/Assets/bytropolis.ico")).Stream;
            _icon = new() { Icon = new System.Drawing.Icon(s, SystemInformation.SmallIconSize), Text = "Bytropolis", Visible = true };
            _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) _window.BringForward(); };
        }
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
