using System.Windows;
using System.Windows.Controls;
using Bytropolis.Core;

namespace Bytropolis.App.Windows;

/// <summary>Hata ekranı (A10). Rapor yalnız panoya kopyalanır, hiçbir yere gönderilmez.</summary>
public sealed class ErrorWindow : Window
{
    /// <summary>O sırada dosya değiştiren bir işlem sürüyor muydu?</summary>
    public static bool FilesMayHaveChanged { get; set; }

    public ErrorWindow(Exception error)
    {
        var t = Texts.Current;
        Ui.Dialog(this, t["error.title"], 540);
        var copy = Ui.Button(t["error.copy"], (_, _) => System.Windows.Clipboard.SetText(Report(error)));
        Content = Ui.Stack(24,
            Ui.Heading(t["error.title"]),
            Ui.Text(t["error.what"] + " " + PathMask.Text(error.Message)),
            Ui.Text(t[FilesMayHaveChanged ? "error.filesMaybe" : "error.filesSafe"], bold: true),
            Ui.Text(t["error.todo"]),
            Ui.Buttons(copy, Ui.Button(t["error.quit"], (_, _) => { Close(); System.Windows.Application.Current.Shutdown(1); }), Ui.Primary(t["error.continue"], (_, _) => Close())));
    }

    public static string Report(Exception e) =>
        PathMask.Text($"Bytropolis {AppInfo.Version}\nWindows {Environment.OSVersion.Version}\n.NET {Environment.Version}\n\n{e}");
}

/// <summary>Kodla kurulan küçük pencerelerin ortak parçaları.</summary>
internal static class Ui
{
    public static void Dialog(Window w, string title, double width)
    {
        w.Title = title;
        w.Width = width;
        w.SizeToContent = SizeToContent.Height;
        w.MaxHeight = SystemParameters.WorkArea.Height - 40;
        w.ResizeMode = ResizeMode.NoResize;
        w.ShowInTaskbar = false;
        var main = System.Windows.Application.Current.MainWindow;
        if (main is { IsVisible: true } && main != w) { w.Owner = main; w.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        w.Icon = main?.Icon;
        w.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) w.Close(); };
    }

    public static StackPanel Stack(double margin, params UIElement?[] children)
    {
        var p = new StackPanel { Margin = new(margin) };
        foreach (var c in children) if (c is not null) p.Children.Add(c);
        return p;
    }

    public static TextBlock Heading(string text, double size = 20) => new() { Text = text, FontSize = size, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 12) };

    public static TextBlock Text(string text, bool bold = false, double opacity = 1) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 10), Opacity = opacity, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
    };

    public static System.Windows.Controls.Button Button(string text, RoutedEventHandler click)
    {
        var b = new System.Windows.Controls.Button { Content = text, Margin = new(0, 0, 8, 0), Padding = new(14, 6, 14, 6), MinWidth = 88 };
        b.Click += click;
        return b;
    }

    public static System.Windows.Controls.Button Primary(string text, RoutedEventHandler click)
    {
        var b = Button(text, click);
        b.IsDefault = true;
        b.SetResourceReference(FrameworkElement.StyleProperty, "AccentButtonStyle");
        return b;
    }

    public static StackPanel Buttons(params UIElement[] buttons)
    {
        var p = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new(0, 12, 0, 0) };
        foreach (var b in buttons) p.Children.Add(b);
        return p;
    }
}
