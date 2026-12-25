using Bytropolis.Core;
using Bytropolis.Shared;
using System.Windows.Forms;

namespace Bytropolis.Launcher;

internal static class Program
{
    private static readonly string Data = Environment.GetEnvironmentVariable("BYTROPOLIS_DATA") is { Length: > 0 } d
        ? Path.GetFullPath(d) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BytropolisData");

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 1 && args[0] == "--guard") return new Guard(new Install(args[1]), Path.Combine(Data, "guard")).Run([.. args.Skip(2)]);

        if (args.Length > 1 && args[0] == "--after")
        {
            // "Şimdi yeniden başlat": kapanan uygulama gerçekten bitmeden kurulum başlamasın.
            try { using var old = System.Diagnostics.Process.GetProcessById(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture)); old.WaitForExit(30_000); }
            catch (ArgumentException) { }
            args = [.. args.Skip(2)];
        }
        var here = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        var install = new Install(Path.GetDirectoryName(here)!);
        if (args.Length > 0 && args[0].StartsWith("--veloapp-", StringComparison.Ordinal))
        {
            // Velopack kurarken, güncellerken ve kaldırırken ana programı böyle çağırır; kısa sürede dönmek gerekir.
            if (args[0] == "--veloapp-uninstall") Integration.RemoveAll(install.Root);
            return 0;
        }
        if (args.Contains("--uninstall")) return Uninstall.Run(install, Data);

        var folder = Path.Combine(Data, "guard");
        var state = GuardState.Load(folder);
        if (install.Exists && (state.Pending ?? state.Trying) is not null && File.Exists(Path.Combine(folder, "Bytropolis.exe")))
        {
            // Bu klasör birazdan değişecek; işi klasörün dışındaki kopya yapar.
            Launch.Start(Path.Combine(folder, "Bytropolis.exe"), ["--guard", install.Root, .. args], folder);
            return 0;
        }
        Launch.Start(Path.Combine(here, Install.AppExe), args, here);
        return 0;
    }
}
