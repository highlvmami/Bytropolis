using System.Windows;
using Bytropolis.Core;
using Bytropolis.Shared;

namespace Bytropolis.Setup;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Texts.Current.Use("system");
        if (args.Contains("--quiet")) return Quiet(args);
        // Birkaç düz ekran için ekran kartı gerekmez; yazılımla çizim her sürücüde aynı çalışır.
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        var app = new Application();
        app.DispatcherUnhandledException += (_, e) => { e.Handled = true; MessageBox.Show(e.Exception.Message, "Bytropolis", MessageBoxButton.OK, MessageBoxImage.Error); app.Shutdown(1); };
        return app.Run(new Wizard());
    }

    /// <summary>Sessiz kurulum: --quiet [--dir "klasör"] [--desktop] [--no-start-menu] [--explorer-menu] [--autostart]. Sonuç çıkış kodudur.</summary>
    private static int Quiet(string[] args)
    {
        var at = Array.IndexOf(args, "--dir");
        var folder = at >= 0 && at + 1 < args.Length ? args[at + 1] : Installer.DefaultFolder;
        try
        {
            new Installer().Run(new(folder, args.Contains("--desktop"), !args.Contains("--no-start-menu"), args.Contains("--explorer-menu"), args.Contains("--autostart")), _ => { }, CancellationToken.None);
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }
}
