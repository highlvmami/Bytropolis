using System.Diagnostics;
using System.IO;
using Bytropolis.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Bytropolis.App.City;

/// <summary>Kurulu programlar ve en son ne zaman açıldıkları (T3). Kayıt defteri yalnız okunur; kaldırma Windows'un kendi ayar sayfasında yapılır.</summary>
public sealed partial class CityController
{
    private sealed record InstalledProgram(string Name, string Publisher, string? Folder, long Bytes);

    private static readonly Dictionary<string, Environment.SpecialFolder> Places = new(StringComparer.OrdinalIgnoreCase)
    {
        ["{6D809377-6AF0-444B-8957-A3773F02200E}"] = Environment.SpecialFolder.ProgramFiles,
        ["{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}"] = Environment.SpecialFolder.ProgramFilesX86,
        ["{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}"] = Environment.SpecialFolder.LocalApplicationData,
    };

    private void WirePrograms()
    {
        _bridge.On("programs", _ => Task.Run(() =>
        {
            try { SendPrograms(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { _log.LogWarning(e, "Kurulu programlar okunamadı"); Toast("programs.failed", bad: true); }
        }));
        _bridge.On("programsOpen", _ => Post("programsOpen", () => Process.Start(new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true })?.Dispose()));
    }

    private void SendPrograms()
    {
        if (_demo) { _bridge.Send("programs", new { rows = Array.Empty<object>(), demo = true }); return; }
        var runs = Runs();
        var rows = new List<object>();
        foreach (var p in Installed())
        {
            var bytes = p.Bytes;
            // Klasörü taranmışsa gerçek boyutu bilinir; kurulumun yazdığı değer çoğu zaman eksiktir.
            if (p.Folder is { } f && _tree is { } t) lock (t.Gate) if (t.Find(f) is > 0 and var id) bytes = t.Allocated(id);
            rows.Add(new { name = p.Name, publisher = p.Publisher, bytes, last = UserAssist.For(p.Name, p.Folder, runs) is { } at ? new DateTimeOffset(at).ToUnixTimeMilliseconds() : 0 });
        }
        _bridge.Send("programs", new { rows, demo = false });
    }

    private static List<InstalledProgram> Installed()
    {
        var found = new Dictionary<string, InstalledProgram>(StringComparer.OrdinalIgnoreCase);
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var list = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
            foreach (var key in list?.GetSubKeyNames() ?? [])
            {
                using var k = list!.OpenSubKey(key);
                // Windows'un kendi listesinde de görünmeyenler: parçalar, güncellemeler, kaldırılamayanlar.
                if (k?.GetValue("DisplayName") is not string name || string.IsNullOrWhiteSpace(name) || k.GetValue("SystemComponent") is 1 || k.GetValue("ParentKeyName") is string { Length: > 0 }) continue;
                if (k.GetValue("UninstallString") is not string && k.GetValue("WindowsInstaller") is not 1) continue;
                var size = k.GetValue("EstimatedSize") is int kb && kb > 0 ? kb * 1024L : 0;
                found.TryAdd(name.Trim(), new(name.Trim(), k.GetValue("Publisher") as string ?? "", FolderOf(k), size));
            }
        }
        return [.. found.Values];
    }

    private static string? FolderOf(RegistryKey k)
    {
        if (k.GetValue("InstallLocation") is string { Length: > 3 } at && Own(at.Trim('"', ' ').TrimEnd('\\'))) return at.Trim('"', ' ').TrimEnd('\\');
        if (k.GetValue("DisplayIcon") is not string icon) return null;
        icon = icon.Trim('"', ' ');
        var exe = icon.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 && Path.GetDirectoryName(icon[..exe]) is { } folder && Own(folder) ? folder : null;
    }

    /// <summary>Windows'un ya da kurulum önbelleğinin klasörü programa ait sayılmaz.</summary>
    private static bool Own(string folder) =>
        Path.IsPathFullyQualified(folder) && Path.GetPathRoot(folder) != folder && !folder.Contains("Package Cache", StringComparison.OrdinalIgnoreCase)
        && !(folder + "\\").StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", StringComparison.OrdinalIgnoreCase)
        && !new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.UserProfile }.Any(f => Environment.GetFolderPath(f).Equals(folder, StringComparison.OrdinalIgnoreCase));

    private static List<(string, DateTime)> Runs()
    {
        var runs = new List<(string, DateTime)>();
        using var root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist");
        foreach (var id in root?.GetSubKeyNames() ?? [])
        {
            using var k = root!.OpenSubKey(id + @"\Count");
            foreach (var name in k?.GetValueNames() ?? [])
            {
                if (k!.GetValue(name) is not byte[] value || UserAssist.LastRun(value) is not { } at) continue;
                var path = UserAssist.Decode(name);
                if (path.Length > 38 && path[0] == '{' && Places.TryGetValue(path[..38], out var place)) path = Environment.GetFolderPath(place) + path[38..];
                runs.Add((path, at));
            }
        }
        return runs;
    }
}
