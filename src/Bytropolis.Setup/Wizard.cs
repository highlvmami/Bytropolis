using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Bytropolis.Core;
using Bytropolis.Shared;
using Microsoft.Win32;
using Path = System.IO.Path;

namespace Bytropolis.Setup;

/// <summary>Hoş geldin → Lisans → Konum → Bileşenler → Özet → Kurulum → Bitti (W1).</summary>
public sealed class Wizard : Window
{
    private enum Step { Welcome, License, Folder, Parts, Summary, Working, Done, Failed }

    private static readonly string[] Names = ["welcome", "license", "folder", "parts", "summary", "working", "done"];
    /// <summary>Logodaki sekiz blok: x, tabandan yükseklik, ışığı yanıyor mu. Kurulum ilerledikçe yükselirler.</summary>
    private static readonly (double X, double H, bool On)[] Blocks = [(0, 18, false), (7, 30, true), (14, 24, false), (21, 46, true), (28, 36, true), (35, 22, false), (42, 32, false), (49, 14, true)];

    private readonly Texts _t = Texts.Current;
    private readonly Skin _skin = new(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0);
    private readonly StackPanel _steps = new() { Margin = new(24, 28, 12, 0) };
    private readonly Canvas _city = new() { Width = 190, Height = 170, VerticalAlignment = VerticalAlignment.Bottom, ClipToBounds = true, IsHitTestVisible = false };
    private readonly ContentControl _page = new() { Focusable = false };
    private readonly DockPanel _bar = new() { LastChildFill = false, Margin = new(0, 16, 0, 0) };
    private readonly CancellationTokenSource _cancel = new();
    private Step _step;
    private NewerSetup? _newer;
    private string _folder = Installer.DefaultFolder;
    private bool _desktop = true, _start = true, _menu = true, _auto, _launch = true, _busy;
    private string _error = "";

    public Wizard()
    {
        Title = _t["setup.title"];
        (Width, Height, ResizeMode, WindowStartupLocation) = (760, 520, ResizeMode.CanMinimize, WindowStartupLocation.CenterScreen);
        (FontFamily, FontSize, Background, Foreground) = (new("Segoe UI Variable Text, Segoe UI"), 14, _skin.Page, _skin.Ink);
        using (var s = typeof(Wizard).Assembly.GetManifestResourceStream("icon")!) Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        UseLayoutRounding = true;
        var side = new Grid { Width = 190, Background = _skin.Side, Children = { _city, _steps } };
        DockPanel.SetDock(side, Dock.Left);
        DockPanel.SetDock(_bar, Dock.Bottom);
        Content = new DockPanel { Children = { side, new DockPanel { Margin = new(32, 26, 28, 20), Children = { _bar, _page } } } };
        DrawCity(0);
        Go(Step.Welcome);
        Closing += (_, e) => { if (_busy) { e.Cancel = true; AskCancel(); } };
        Loaded += async (_, _) => { _newer = await Task.Run(Web.Newer); if (_newer is not null && _step == Step.Welcome) Go(Step.Welcome); };
    }

    private void Go(Step step)
    {
        _step = step;
        DrawSteps();
        _bar.Children.Clear();
        _page.Content = step switch
        {
            Step.Welcome => Welcome(), Step.License => License(), Step.Folder => Folder(), Step.Parts => Parts(),
            Step.Summary => Summary(), Step.Working => Working(), Step.Done => Done(), _ => Failed(),
        };
        Dispatcher.BeginInvoke(new Action(() => (_bar.Children.OfType<Button>().FirstOrDefault(b => b.IsDefault) ?? _bar.Children.OfType<Button>().FirstOrDefault())?.Focus()), System.Windows.Threading.DispatcherPriority.Input);
    }

    private StackPanel Welcome()
    {
        Right("setup.next", () => Go(Step.License), main: true);
        Right("common.cancel", Close, cancel: true);
        var page = Page("setup.welcome.title", Line(_t["setup.welcome.text"]), Line(_t.Format("setup.welcome.version", Installer.Version), soft: true));
        if (_newer is { } n)
        {
            var get = Make(_t.Format("setup.newer.get", n.Version), () => GetNewer(n), false);
            get.HorizontalAlignment = HorizontalAlignment.Left;
            page.Children.Add(new Border
            {
                Background = _skin.Card, CornerRadius = new(8), Padding = new(14), Margin = new(0, 14, 0, 0),
                Child = new StackPanel { Children = { Line(_t.Format("setup.newer.text", n.Version, Installer.Version)), get } },
            });
        }
        var language = new ComboBox { Width = 130, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 18, 0, 0) };
        AutomationProperties.SetName(language, "Dil / Language");
        foreach (var (code, name) in new[] { ("tr", "Türkçe"), ("en", "English") }) language.Items.Add(new ComboBoxItem { Content = name, Tag = code, IsSelected = _t.Language == code });
        language.SelectionChanged += (_, _) => { _t.Use((string)((ComboBoxItem)language.SelectedItem).Tag); Title = _t["setup.title"]; Go(Step.Welcome); };
        page.Children.Add(language);
        return page;
    }

    private StackPanel License()
    {
        using var r = new StreamReader(typeof(Wizard).Assembly.GetManifestResourceStream("LICENSE")!);
        var text = new TextBox { Text = r.ReadToEnd(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 215, Padding = new(10), Background = _skin.Card, Foreground = _skin.Ink, BorderBrush = _skin.Edge, FontSize = 12.5 };
        AutomationProperties.SetName(text, _t["setup.license.title"]);
        var next = Right("setup.license.accept", () => Go(Step.Folder), main: true);
        next.MinWidth = 120;
        BackTo(Step.Welcome);
        return Page("setup.license.title", Line(_t["setup.license.text"]), text);
    }

    private StackPanel Folder()
    {
        var next = Right("setup.next", () => Go(Step.Parts), main: true);
        BackTo(Step.License);
        var box = new TextBox { Text = _folder, Padding = new(8, 6, 8, 6), Background = _skin.Card, Foreground = _skin.Ink, BorderBrush = _skin.Edge, CaretBrush = _skin.Ink };
        AutomationProperties.SetName(box, _t["setup.folder.title"]);
        var space = Line("", soft: true);
        var problem = Line("");
        problem.Foreground = _skin.Bad;
        AutomationProperties.SetLiveSetting(problem, AutomationLiveSetting.Polite);
        void Check()
        {
            _folder = box.Text.Trim();
            var bad = Installer.Check(_folder);
            problem.Text = bad is null ? "" : _t[bad];
            next.IsEnabled = bad is null;
            space.Text = _t.Format("setup.folder.space", _t.Size(Installer.NeededBytes), Installer.Free(_folder) is { } f ? _t.Size(f) : "?");
        }
        box.TextChanged += (_, _) => Check();
        Check();
        var pick = Make(_t["setup.folder.pick"], () =>
        {
            using var d = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = Directory.Exists(_folder) ? _folder : "", Description = _t["setup.folder.title"] };
            if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            // Seçilen klasör doluysa içine kendi klasörümüzü açarız, var olan dosyaların arasına yazmayız.
            box.Text = new Install(d.SelectedPath).Exists || !Directory.EnumerateFileSystemEntries(d.SelectedPath).Any() ? d.SelectedPath : Path.Combine(d.SelectedPath, Integration.Name);
        }, false);
        pick.HorizontalAlignment = HorizontalAlignment.Left;
        pick.Margin = new(0, 10, 0, 14);
        return Page("setup.folder.title", Line(_t["setup.folder.text"]), box, pick, space, problem);
    }

    private StackPanel Parts()
    {
        Right("setup.next", () => Go(Step.Summary), main: true);
        BackTo(Step.Folder);
        CheckBox Part(string key, long bytes, bool on, Action<bool>? set)
        {
            var row = new DockPanel { Width = 440 };
            var size = new TextBlock { Text = _t.Size(bytes), Foreground = _skin.Soft };
            DockPanel.SetDock(size, Dock.Right);
            row.Children.Add(size);
            row.Children.Add(new TextBlock { Text = _t[key], TextWrapping = TextWrapping.Wrap });
            var c = new CheckBox { Content = row, IsChecked = on, IsEnabled = set is not null, Foreground = _skin.Ink, Margin = new(0, 0, 0, 14), VerticalContentAlignment = VerticalAlignment.Top };
            AutomationProperties.SetName(c, _t[key]);
            c.Click += (_, _) => set?.Invoke(c.IsChecked == true);
            return c;
        }
        // Kısayol bir küme, kayıt defteri satırları birkaç yüz bayttır.
        return Page("setup.parts.title",
            Part("setup.parts.app", Installer.InstalledBytes + Installer.PayloadBytes, true, null),
            Part("setup.parts.desktop", 4096, _desktop, v => _desktop = v),
            Part("setup.parts.start", 4096, _start, v => _start = v),
            Part("setup.parts.menu", 600, _menu, v => _menu = v),
            Part("setup.parts.auto", 100, _auto, v => _auto = v));
    }

    private StackPanel Summary()
    {
        Right("setup.install", () => Go(Step.Working), main: true);
        BackTo(Step.Parts);
        var chosen = new List<string> { _t["setup.parts.app"] };
        if (_desktop) chosen.Add(_t["setup.parts.desktop"]);
        if (_start) chosen.Add(_t["setup.parts.start"]);
        if (_menu) chosen.Add(_t["setup.parts.menu"]);
        if (_auto) chosen.Add(_t["setup.parts.auto"]);
        var page = Page("setup.summary.title", Line(_t["setup.summary.where"], soft: true), Line(Path.GetFullPath(_folder)), Line(_t["setup.summary.what"], soft: true), Line(string.Join("\n", chosen.Select(c => "•  " + c))));
        if (new Install(_folder).Exists) page.Children.Add(Line(_t["setup.summary.over"]));
        if (!Installer.HasWebView) page.Children.Add(Line(_t["setup.summary.webview"]));
        page.Children.Add(Line(_t["setup.summary.admin"], soft: true));
        return page;
    }

    private StackPanel Working() => Work("setup.working.title", report =>
        new Installer().Run(new(_folder, _desktop, _start, _menu, _auto), report, _cancel.Token), () => Go(Step.Done));

    private void GetNewer(NewerSetup n)
    {
        _step = Step.Working;
        DrawSteps();
        _bar.Children.Clear();
        var file = Path.Combine(Path.GetTempPath(), "bytropolis-" + Guid.NewGuid().ToString("N"), "Bytropolis-Setup.exe");
        _page.Content = Work("setup.newer.title", report =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            Web.Download(n.Url, file, f => report(new(_t["setup.newer.title"], f, null)), _cancel.Token);
            if (!Install.Sha256(file).Equals(n.Sha256, StringComparison.OrdinalIgnoreCase)) { File.Delete(file); throw new SetupException(_t["setup.error.hash"]); }
        }, () => { Process.Start(new ProcessStartInfo(file) { UseShellExecute = false })!.Dispose(); Close(); });
    }

    private StackPanel Work(string title, Action<Action<Progress>> work, Action then)
    {
        var bar = new ProgressBar { Height = 8, Margin = new(0, 14, 0, 10), Maximum = 1, Foreground = _skin.Lamp, Background = _skin.Card, BorderThickness = new(0) };
        var step = Line(_t["setup.step.unpack"]);
        var left = Line("", soft: true);
        AutomationProperties.SetName(bar, _t[title]);
        AutomationProperties.SetLiveSetting(step, AutomationLiveSetting.Polite);
        Right("common.cancel", AskCancel, cancel: true);
        _busy = true;
        var last = 0;
        void Report(Progress p)
        {
            // Sık bildirim arayüzü boğmasın.
            var now = Environment.TickCount;
            if (p.Fraction is not (null or 1) && now - last < 60 && step.Dispatcher.Thread != Thread.CurrentThread) return;
            last = now;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                step.Text = p.Step;
                bar.IsIndeterminate = p.Fraction is null;
                if (p.Fraction is { } f) { bar.Value = f; DrawCity(f); }
                left.Text = p.Left is { } l ? _t.Format("setup.left", Math.Max(1, (int)Math.Ceiling(l.TotalSeconds))) : "";
            }));
        }
        Task.Run(() => work(Report)).ContinueWith(t =>
        {
            _busy = false;
            if (t.Exception?.GetBaseException() is { } e)
            {
                _error = e is OperationCanceledException ? _t["setup.canceled"] : e is SetupException ? e.Message : _t["setup.error.other"] + "\n" + e.Message;
                DrawCity(0);
                Go(Step.Failed);
            }
            else then();
        }, TaskScheduler.FromCurrentSynchronizationContext());
        return Page(title, bar, step, left);
    }

    private StackPanel Done()
    {
        DrawCity(1);
        Right("setup.finish", () =>
        {
            if (_launch) Process.Start(new ProcessStartInfo(Integration.LauncherIn(Path.GetFullPath(_folder))) { UseShellExecute = false, WorkingDirectory = Path.GetFullPath(_folder) })!.Dispose();
            Close();
        }, main: true);
        var run = new CheckBox { Content = _t["setup.done.launch"], IsChecked = _launch, Foreground = _skin.Ink, Margin = new(0, 10, 0, 0) };
        run.Click += (_, _) => _launch = run.IsChecked == true;
        return Page("setup.done.title", Line(_t["setup.done.text"]), run);
    }

    private StackPanel Failed()
    {
        Right("setup.close", Close, main: true);
        return Page("setup.failed.title", Line(_error), Line(_t["setup.failed.text"], soft: true));
    }

    private void AskCancel()
    {
        if (!_busy) { Close(); return; }
        if (new Install(_folder).Exists && _step == Step.Working && Integration.InstalledAt is not null && File.Exists(Path.Combine(_folder, "current", "sq.version")))
        {
            MessageBox.Show(this, _t["setup.cannotCancel"], Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (MessageBox.Show(this, _t["setup.askCancel"], Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes) _cancel.Cancel();
    }

    // ---- Parçalar ----
    private StackPanel Page(string title, params UIElement[] rows)
    {
        var p = new StackPanel();
        var h = new TextBlock { Text = _t[title], FontSize = 25, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 16) };
        p.Children.Add(h);
        foreach (var r in rows) p.Children.Add(r);
        return p;
    }

    private TextBlock Line(string text, bool soft = false) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 10), LineHeight = 21, Foreground = soft ? _skin.Soft : _skin.Ink };

    private Button Right(string key, Action click, bool main = false, bool cancel = false)
    {
        var b = Make(_t[key], click, main);
        (b.IsDefault, b.IsCancel) = (main, cancel);
        b.Margin = new(10, 0, 0, 0);
        DockPanel.SetDock(b, Dock.Right);
        _bar.Children.Add(b);
        return b;
    }

    private void BackTo(Step step)
    {
        var b = Make(_t["setup.back"], () => Go(step), false);
        DockPanel.SetDock(b, Dock.Right);
        _bar.Children.Add(b);
    }

    private Button Make(string text, Action click, bool main)
    {
        var b = new Button { Content = text, MinWidth = 96, Template = Skin.ButtonShape, Background = main ? _skin.Deep : _skin.Card, Foreground = main ? _skin.OnDeep : _skin.Ink, BorderBrush = _skin.Edge, Cursor = Cursors.Hand, FocusVisualStyle = null };
        b.Click += (_, _) => click();
        return b;
    }

    private void DrawSteps()
    {
        _steps.Children.Clear();
        var now = Math.Min((int)_step, (int)Step.Done);
        for (var i = 0; i < Names.Length; i++)
            _steps.Children.Add(new TextBlock { Text = _t["setup.name." + Names[i]], Foreground = i == now ? Brushes.White : _skin.SideText, FontWeight = i == now ? FontWeights.SemiBold : FontWeights.Normal, Margin = new(0, 0, 0, 9), TextWrapping = TextWrapping.Wrap });
    }

    /// <summary>Sekiz blok ilerlemeyle birlikte sırayla yükselir; boş kısımları temel olarak görünür.</summary>
    private void DrawCity(double fraction)
    {
        const double k = 2.6;
        if (_city.Children.Count == 0)
            foreach (var (x, _, on) in Blocks)
            {
                var r = new Rectangle { Width = 6 * k, Height = 5, RadiusX = 2, RadiusY = 2, Fill = on ? _skin.Lamp : _skin.Dim };
                Canvas.SetLeft(r, 20 + x * k);
                Canvas.SetBottom(r, 0);
                _city.Children.Add(r);
            }
        for (var i = 0; i < Blocks.Length; i++)
        {
            var part = Math.Max(0, Math.Min(1, fraction * Blocks.Length - i));
            var height = 5 + part * (Blocks[i].H * k - 5);
            var r = (Rectangle)_city.Children[i];
            if (SystemParameters.ClientAreaAnimation) r.BeginAnimation(HeightProperty, new DoubleAnimation(height, TimeSpan.FromMilliseconds(350)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            else r.Height = height;
        }
    }
}

internal sealed class Skin(bool dark)
{
    private static SolidColorBrush B(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
    public Brush Page { get; } = B(dark ? "#172227" : "#FAFAF7");
    public Brush Card { get; } = B(dark ? "#22323A" : "#ECEFEC");
    public Brush Edge { get; } = B(dark ? "#3C5058" : "#C6CFCF");
    public Brush Ink { get; } = B(dark ? "#EAF1F2" : "#17323A");
    public Brush Soft { get; } = B(dark ? "#A5B7BC" : "#526A71");
    public Brush Deep { get; } = B(dark ? "#7CC3CF" : "#1D5A68");
    public Brush OnDeep { get; } = B(dark ? "#0E2027" : "#FFFFFF");
    public Brush Bad { get; } = B(dark ? "#FF98A5" : "#A83244");
    public Brush Lamp { get; } = B("#F2B134");
    public Brush Dim { get; } = B("#6BA6A5");
    public Brush Side { get; } = B("#17323A");
    public Brush SideText { get; } = B("#9DB4BA");

    public static ControlTemplate ButtonShape { get; } = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Border x:Name="Ring" BorderThickness="2" BorderBrush="Transparent" CornerRadius="9" Margin="-3" Padding="1">
            <Border x:Name="Face" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1" CornerRadius="7" Padding="16,7">
              <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" RecognizesAccessKey="False" />
            </Border>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Face" Property="Opacity" Value="0.86" /></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Ring" Property="BorderBrush" Value="#F2B134" /></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter TargetName="Face" Property="Opacity" Value="0.4" /></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
}
