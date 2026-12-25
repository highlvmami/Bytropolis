using System.Windows;
using System.Windows.Controls;
using Bytropolis.Shared;
using Bytropolis.Updating;
using Microsoft.Extensions.DependencyInjection;

namespace Bytropolis.App.Windows;

/// <summary>Güncelleme ve Windows bütünleşmesi sekmeleri (G3–G6, G12, A6).</summary>
public sealed partial class SettingsWindow
{
    private readonly UpdateService _updates = Program.Services.GetRequiredService<UpdateService>();
    private readonly UpdateUi _updateUi = Program.Services.GetRequiredService<UpdateUi>();

    partial void AddTabs(Action<string, UIElement?[]> tab)
    {
        tab("settings.update", UpdateRows());
        if (InstallRoot is { } root) tab("settings.windows", WindowsRows(root));
        tab("settings.app", AppRows());
        tab("about.title", AboutRows());
    }

    private static string? InstallRoot
    {
        get
        {
            var i = new Install(System.IO.Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd('\\'))!);
            return i.Exists && System.IO.File.Exists(Integration.LauncherIn(i.Root)) ? i.Root : null;
        }
    }

    private UIElement?[] UpdateRows()
    {
        var info = Ui.Text("");
        var result = Ui.Text("", bold: true);
        System.Windows.Automation.AutomationProperties.SetLiveSetting(result, System.Windows.Automation.AutomationLiveSetting.Polite);
        var check = Ui.Button(_t["update.check"], async (_, _) => await _updates.CheckAsync(download: true));
        var restart = Ui.Primary(_t["update.restart"], (_, _) => _updateUi.Restart(this));
        restart.IsDefault = false;
        var skip = Ui.Button(_t["update.skip"], (_, _) => { if (_updates.Status.Version is { } v) _updates.Skip(v); });
        void Show(UpdateStatus s) => Dispatcher.BeginInvoke(() =>
        {
            var last = S.LastUpdateCheck is { } at ? at.LocalDateTime.ToString("g", _t.Culture) : _t["update.never"];
            info.Text = _t.Format("update.installed", AppInfo.Version) + "\n" + _t.Format("update.last", last);
            result.Text = _updateUi.Describe(s);
            check.IsEnabled = s.State is not (UpdateState.Checking or UpdateState.Downloading);
            restart.Visibility = s.State == UpdateState.Ready ? Visibility.Visible : Visibility.Collapsed;
            skip.Visibility = s.State is UpdateState.Ready or UpdateState.Available ? Visibility.Visible : Visibility.Collapsed;
        });
        Show(_updates.Status);
        _updates.Changed += Show;
        Closed += (_, _) => _updates.Changed -= Show;
        return
        [
            info,
            new WrapPanel { Margin = new(0, 0, 0, 10), Children = { check, restart, skip } },
            result,
            Check("update.auto", S.AutoUpdate, v => S with { AutoUpdate = v }),
            Choice("update.channel", S.Channel, v => S with { Channel = v, SkippedVersion = null }, ["stable", "beta"]),
            Ui.Buttons(Ui.Button(_t["news.title"], (_, _) => _updateUi.ShowNews())),
        ];
    }

    private UIElement?[] WindowsRows(string root) =>
    [
        Toggle("windows.menu", Integration.HasMenu, on => Integration.ExplorerMenu(root, on, _t["windows.menuText"])),
        Toggle("windows.start", Integration.HasAutoStart, on => Integration.AutoStart(root, on)),
    ];

    private System.Windows.Controls.CheckBox Toggle(string key, bool value, Action<bool> set)
    {
        var c = new System.Windows.Controls.CheckBox { Content = new TextBlock { Text = _t[key], TextWrapping = TextWrapping.Wrap }, IsChecked = value, Margin = new(0, 0, 0, 10) };
        c.Click += (_, _) => set(c.IsChecked == true);
        return c;
    }
}
