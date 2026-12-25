#nullable enable
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Bytropolis.Shared;

/// <summary>Uygulamanın Windows'taki kendi kayıtları: kısayollar, sağ tık menüsü, açılışta başlatma, kaldırma satırı. Başka hiçbir kayda dokunmaz.</summary>
public static class Integration
{
    public const string Name = "Bytropolis";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Name;
    private static readonly string[] MenuKeys = [@"Software\Classes\Directory\shell\" + Name, @"Software\Classes\Drive\shell\" + Name];

    private static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Name + ".lnk");
    private static string StartLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk");
    public static string LauncherIn(string root) => Path.Combine(root, "current", Name + ".exe");

    public static void Desktop(string root, bool on) => Link(DesktopLink, root, on);
    public static void StartMenu(string root, bool on) => Link(StartLink, root, on);

    public static bool HasMenu { get { using var k = Registry.CurrentUser.OpenSubKey(MenuKeys[0]); return k is not null; } }
    public static bool HasAutoStart { get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue(Name) is not null; } }

    /// <summary>Gezgin'de klasör ve sürücü sağ tık menüsü. Klasör adı tek bir argüman olarak verilir.</summary>
    public static void ExplorerMenu(string root, bool on, string text)
    {
        foreach (var key in MenuKeys)
        {
            if (!on)
            {
                using (var old = Registry.CurrentUser.OpenSubKey(key + @"\command"))
                    if (old is not null && !Opens(old.GetValue("") as string, root)) continue;
                Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
                continue;
            }
            Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
            using var k = Registry.CurrentUser.CreateSubKey(key);
            k.SetValue("", text);
            k.SetValue("Icon", "\"" + LauncherIn(root) + "\"");
            using var c = k.CreateSubKey("command");
            // Sürücü kökü "C:\" kapanış tırnağını kaçırmasın diye sonda nokta vardır.
            c.SetValue("", "\"" + LauncherIn(root) + "\" --open \"%V\\.\"");
        }
    }

    public static void AutoStart(string root, bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue(Name, "\"" + LauncherIn(root) + "\" --tray");
        else if (Opens(k.GetValue(Name) as string, root)) k.DeleteValue(Name, throwOnMissingValue: false);
    }

    /// <summary>Ayarlar &gt; Uygulamalar'daki "Kaldır" düğmesi önce bizim sorumuzu açar (W9).</summary>
    public static void OwnUninstall(string root)
    {
        using var k = Registry.CurrentUser.OpenSubKey(UninstallKey, writable: true);
        if (k is null || k.GetValue("InstallLocation") is string at && !SamePath(at, root)) return;
        k.SetValue("UninstallString", "\"" + LauncherIn(root) + "\" --uninstall");
    }

    /// <summary>Yarıda kesilen kurulumun kaldırma satırı. Başka klasördeki kurulu kopyanın satırına dokunmaz.</summary>
    public static void RemoveUninstallEntry(string root)
    {
        using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey))
            if (k?.GetValue("InstallLocation") is not string at || !SamePath(at, root)) return;
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
    }

    /// <summary>Kurulu kopyanın yeri; yoksa null.</summary>
    public static string? InstalledAt
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(UninstallKey);
            return k?.GetValue("InstallLocation") is string { Length: > 0 } at && File.Exists(Path.Combine(at, "Update.exe")) ? at.TrimEnd('\\') : null;
        }
    }

    public static void RemoveAll(string root)
    {
        foreach (var link in new[] { DesktopLink, StartLink })
            RemoveOwn(link, root);
        ExplorerMenu(root, false, "");
        AutoStart(root, false);
    }

    private static bool SamePath(string a, string b) => string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Kayıttaki komut bu kopyayı mı açıyor?</summary>
    internal static bool Opens(string? command, string root) => command?.StartsWith("\"" + LauncherIn(root) + "\"", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Yalnız bu kopyayı açan kısayol silinir. Başka klasördeki kopyanınki ya da nereye gittiği okunamayan kalır.</summary>
    private static void RemoveOwn(string file, string root)
    {
        if (File.Exists(file) && TargetOf(file) is { } t && t.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) File.Delete(file);
    }

    internal static void Link(string file, string root, bool on)
    {
        if (!on) { RemoveOwn(file, root); return; }
        var link = (IShellLinkW)new ShellLink();
        link.SetPath(LauncherIn(root));
        link.SetWorkingDirectory(root);
        link.SetIconLocation(LauncherIn(root), 0);
        ((IPersistFile)link).Save(file, true);
    }

    private static string? TargetOf(string file)
    {
        try
        {
            var link = (IShellLinkW)new ShellLink();
            ((IPersistFile)link).Load(file, 0);
            var path = new StringBuilder(1024);
            link.GetPath(path, path.Capacity, IntPtr.Zero, 4);
            return path.Length == 0 ? null : path.ToString();
        }
        catch (COMException) { return null; }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, IntPtr data, uint flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int size);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int size);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int size);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int show);
        void SetShowCmd(int show);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010B-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid id);
        [PreserveSig] int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string file, uint mode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string file, [MarshalAs(UnmanagedType.Bool)] bool remember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string file);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string file);
    }
}
