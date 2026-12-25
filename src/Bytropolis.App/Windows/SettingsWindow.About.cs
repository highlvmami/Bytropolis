using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Bytropolis.Core;

namespace Bytropolis.App.Windows;

/// <summary>Uygulama ve Hakkında sekmeleri (A8, A9, A11).</summary>
public sealed partial class SettingsWindow
{
    private UIElement?[] AppRows() =>
    [
        Check("settings.tray", S.Tray, v => S with { Tray = v }),
        Ui.Text(_t["settings.trayAbout"], opacity: 0.75),
        Ui.Text(_t["settings.file"], bold: true),
        Ui.Text(_t["settings.fileAbout"], opacity: 0.75),
        new WrapPanel { Children = { Ui.Button(_t["settings.export"], (_, _) => Export()), Ui.Button(_t["settings.import"], (_, _) => Import()) } },
    ];

    private void Export()
    {
        var d = new Microsoft.Win32.SaveFileDialog { Title = _t["settings.export"], Filter = "JSON|*.json", FileName = "bytropolis-ayarlar.json", DefaultExt = ".json" };
        if (d.ShowDialog(this) != true) return;
        try { _store.Export(d.FileName); Say("settings.exported"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("error.save", bad: true); }
    }

    private void Import()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = _t["settings.import"], Filter = "JSON|*.json" };
        if (d.ShowDialog(this) != true) return;
        try { _store.Import(d.FileName); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { Say("settings.importBad", bad: true); return; }
        Save(S, restart: true, replan: true);
        Say("settings.imported");
    }

    private void Say(string key, bool bad = false) =>
        System.Windows.MessageBox.Show(this, _t[key], _t["settings.title"], MessageBoxButton.OK, bad ? MessageBoxImage.Warning : MessageBoxImage.Information);

    private UIElement?[] AboutRows() =>
    [
        new System.Windows.Controls.Image { Source = Icon, Width = 64, Height = 64, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Margin = new(0, 0, 0, 10) },
        Ui.Heading("Bytropolis " + AppInfo.Version),
        Ui.Text(_t["about.text"]),
        Ui.Text(_t["about.privacy"]),
        new WrapPanel
        {
            Margin = new(0, 0, 0, 14), Children =
            {
                Ui.Button(_t["about.repo"], (_, _) => Process.Start(new ProcessStartInfo(AppPaths.RepositoryUrl) { UseShellExecute = true })),
                Ui.Button(_t["news.title"], (_, _) => _updateUi.ShowNews()),
            },
        },
        Long("about.license", "LICENSE"),
        Long("about.notices", "THIRD-PARTY-NOTICES.md"),
    ];

    private Expander Long(string key, string resource)
    {
        using var r = new StreamReader(typeof(SettingsWindow).Assembly.GetManifestResourceStream(resource)!);
        var box = new System.Windows.Controls.TextBox
        {
            Text = r.ReadToEnd(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontSize = 12,
        };
        System.Windows.Automation.AutomationProperties.SetName(box, _t[key]);
        return new Expander { Header = _t[key], Content = box, Margin = new(0, 0, 0, 8) };
    }
}
