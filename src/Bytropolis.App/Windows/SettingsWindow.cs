using System.Windows;
using System.Windows.Controls;
using Bytropolis.App.City;
using Bytropolis.Core;
using Bytropolis.Storage;

namespace Bytropolis.App.Windows;

/// <summary>Ayarlar. Değişiklik anında uygulanır.</summary>
public sealed partial class SettingsWindow : Window
{
    private readonly SettingsStore _store;
    private readonly CityController _city;
    private readonly Texts _t = Texts.Current;

    public SettingsWindow(SettingsStore store, CityController city)
    {
        (_store, _city) = (store, city);
        Ui.Dialog(this, _t["settings.title"], 640);
        SizeToContent = SizeToContent.Manual;
        Height = Math.Min(680, SystemParameters.WorkArea.Height - 40);
        ResizeMode = ResizeMode.CanResize;
        MinWidth = 460;
        MinHeight = 360;
        Build();
    }

    private AppSettings S => _store.Current;

    private void Build(int tab = 0)
    {
        Title = _t["settings.title"];
        var tabs = new System.Windows.Controls.TabControl { Margin = new(12) };
        void Tab(string key, params UIElement?[] rows) => tabs.Items.Add(new TabItem { Header = _t[key], Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = Ui.Stack(18, rows) } });
        Tab("settings.look",
            Choice("settings.language", S.Language, v => S with { Language = v }, ["system", "tr", "en"], restart: true),
            Choice("settings.theme", S.Theme, v => S with { Theme = v }, ["system", "light", "dark"], restart: true),
            Choice("settings.cityTheme", S.CityTheme, v => S with { CityTheme = v }, ["miniature", "modern", "neon", "pastel", "winter", "desert", "space", "medieval"]),
            Choice("settings.quality", S.Quality, v => S with { Quality = v }, ["auto", "low", "medium", "high"], replan: true),
            Check("settings.colorBlind", S.ColorBlind, v => S with { ColorBlind = v }),
            Check("settings.logical", S.ShowLogicalSize, v => S with { ShowLogicalSize = v }, replan: true),
            Check("settings.reduceMotion", S.ReduceMotion, v => S with { ReduceMotion = v }));
        Tab("settings.city",
            Check("settings.dayNight", S.DayNight, v => S with { DayNight = v }),
            Check("settings.weather", S.Weather, v => S with { Weather = v }),
            Check("settings.traffic", S.Traffic, v => S with { Traffic = v }),
            Check("settings.scenery", S.Scenery, v => S with { Scenery = v }),
            Check("settings.live", S.LiveWatch, v => S with { LiveWatch = v }),
            Check("settings.sound", S.Sound, v => S with { Sound = v }),
            Check("settings.weekly", S.WeeklySummary, v => S with { WeeklySummary = v }),
            Number("settings.lowSpace", S.LowSpaceGb, 0, 1000, v => S with { LowSpaceGb = v }),
            Number("settings.abandoned", S.AbandonedDays, 30, 3650, v => S with { AbandonedDays = v }));
        Tab("settings.scan",
            Paths("settings.excluded", "settings.excludedAbout", S.Excluded, v => S with { Excluded = v }, patterns: true),
            Ui.Buttons(Ui.Button(_t["settings.rescan"], (_, _) => { _city.Rescan(); Close(); })));
        Tab("time.title",
            Ui.Text(_t["settings.historyAbout"]),
            Number("settings.snapshotLimit", S.SnapshotLimitMb, 10, 5000, v => S with { SnapshotLimitMb = v }),
            Number("settings.snapshotFile", S.SnapshotMinFileMb, 1, 1000, v => S with { SnapshotMinFileMb = v }),
            Ui.Text(_t.Format("settings.snapshotUsed", ByteSize.Format(_city.HistoryBytes(), _t.Culture))),
            Ui.Buttons(Ui.Button(_t["settings.snapshotClear"], (_, _) => { if (System.Windows.MessageBox.Show(this, _t["settings.snapshotClearAsk"], _t["settings.snapshotClear"], MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes) { _city.ClearHistory(); Build(((System.Windows.Controls.TabControl)Content).SelectedIndex); } })));
        Tab("settings.protection",
            Ui.Text(_t["settings.builtIn"]),
            Paths("settings.protected", "settings.protectedAbout", S.UserProtected, v => S with { UserProtected = v }, patterns: false));
        AddTabs((k, r) => Tab(k, r));
        tabs.SelectedIndex = tab;
        Content = tabs;
    }

    private void Save(AppSettings next, bool restart, bool replan)
    {
        _store.Update(_ => next);
        if (restart) { ((System.Windows.Application.Current.MainWindow as MainWindow)!).ApplyAppearance(); Build(((System.Windows.Controls.TabControl)Content).SelectedIndex); }
        _city.SettingsChanged(replan);
    }

    private StackPanel Choice(string key, string value, Func<string, AppSettings> set, string[] options, bool restart = false, bool replan = false)
    {
        var box = new System.Windows.Controls.ComboBox { MinWidth = 220, HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
        System.Windows.Automation.AutomationProperties.SetName(box, _t[key]);
        foreach (var o in options) box.Items.Add(new ComboBoxItem { Content = _t[$"{key}.{o}"], Tag = o, IsSelected = o == value });
        box.SelectionChanged += (_, _) => Save(set((string)((ComboBoxItem)box.SelectedItem).Tag), restart, replan);
        return new StackPanel { Margin = new(0, 0, 0, 14), Children = { new TextBlock { Text = _t[key], Margin = new(0, 0, 0, 5) }, box } };
    }

    private System.Windows.Controls.CheckBox Check(string key, bool value, Func<bool, AppSettings> set, bool replan = false)
    {
        var c = new System.Windows.Controls.CheckBox { Content = new TextBlock { Text = _t[key], TextWrapping = TextWrapping.Wrap }, IsChecked = value, Margin = new(0, 0, 0, 10) };
        c.Click += (_, _) => Save(set(c.IsChecked == true), false, replan);
        return c;
    }

    private StackPanel Number(string key, int value, int min, int max, Func<int, AppSettings> set)
    {
        var box = new System.Windows.Controls.TextBox { Text = value.ToString(_t.Culture), Width = 110, HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
        System.Windows.Automation.AutomationProperties.SetName(box, _t[key]);
        box.LostKeyboardFocus += (_, _) =>
        {
            if (int.TryParse(box.Text, out var n)) Save(set(Math.Clamp(n, min, max)), false, true);
            box.Text = Math.Clamp(int.TryParse(box.Text, out n) ? n : value, min, max).ToString(_t.Culture);
        };
        return new StackPanel { Margin = new(0, 6, 0, 14), Children = { new TextBlock { Text = _t[key], TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 5) }, box } };
    }

    private StackPanel Paths(string key, string about, IReadOnlyList<string> value, Func<IReadOnlyList<string>, AppSettings> set, bool patterns)
    {
        var list = new System.Windows.Controls.ListBox { Height = 170, Margin = new(0, 0, 0, 8) };
        System.Windows.Automation.AutomationProperties.SetName(list, _t[key]);
        foreach (var v in value) list.Items.Add(v);
        void Store() => Save(set([.. list.Items.Cast<string>()]), false, true);
        void Add(string v) { if (v.Length > 0 && !list.Items.Contains(v)) { list.Items.Add(v); Store(); } }
        var pattern = new System.Windows.Controls.TextBox { Width = 170, Margin = new(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(pattern, _t["settings.pattern"]);
        var row = new WrapPanel { Children = { Ui.Button(_t["settings.addFolder"], (_, _) => { var d = new Microsoft.Win32.OpenFolderDialog(); if (d.ShowDialog(this) == true) Add(d.FolderName); }) } };
        if (patterns)
        {
            row.Children.Add(pattern);
            row.Children.Add(Ui.Button(_t["settings.addPattern"], (_, _) => { Add(pattern.Text.Trim()); pattern.Clear(); }));
        }
        row.Children.Add(Ui.Button(_t["settings.remove"], (_, _) => { if (list.SelectedItem is { } i) { list.Items.Remove(i); Store(); } }));
        return new StackPanel { Children = { Ui.Text(_t[key], bold: true), Ui.Text(_t[about], opacity: 0.75), list, row } };
    }

    partial void AddTabs(Action<string, UIElement?[]> tab);
}
