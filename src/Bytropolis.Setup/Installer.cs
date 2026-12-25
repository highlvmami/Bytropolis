using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using Bytropolis.Core;
using Bytropolis.Shared;
using Microsoft.Win32;

namespace Bytropolis.Setup;

public sealed record Choices(string Folder, bool Desktop, bool StartMenu, bool ExplorerMenu, bool AutoStart);

/// <param name="Fraction">0–1; bilinmiyorsa null.</param>
public sealed record Progress(string Step, double? Fraction, TimeSpan? Left);

/// <summary>Kullanıcıya olduğu gibi gösterilecek, metni hazır hata.</summary>
public sealed class SetupException(string message) : Exception(message);

/// <summary>Kurulumun kendisi. Ekran bilmez; sihirbaz da sessiz kurulum da bunu kullanır.</summary>
public sealed class Installer
{
    public const string WebViewUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";
    private static readonly Assembly Me = typeof(Installer).Assembly;
    private readonly Texts _t = Texts.Current;

    public static string Version { get; } = Me.GetName().Version.ToString(3);
    public static long InstalledBytes { get; } = long.Parse(Me.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == "InstalledBytes").Value);
    public static long PayloadBytes { get; } = PayloadSize();
    /// <summary>Kurulum dosyasının geçici kopyası, saklanan paket ve açılmış uygulama.</summary>
    public static long NeededBytes => InstalledBytes + 2 * PayloadBytes;
    public static bool HasPayload => PayloadBytes > 0;

    private static long PayloadSize() { using var s = Me.GetManifestResourceStream("payload"); return s?.Length ?? 0; }

    public static string DefaultFolder => Integration.InstalledAt
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Integration.Name);

    /// <summary>Klasör uygunsa null, değilse nedeninin metin anahtarı. Dolu ve bizim olmayan klasöre asla kurulmaz.</summary>
    public static string? Check(string folder)
    {
        string full;
        try { full = Path.GetFullPath(folder); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return "setup.bad.path"; }
        if (!Path.IsPathRooted(folder) || full.StartsWith(@"\\", StringComparison.Ordinal) || Path.GetDirectoryName(full.TrimEnd('\\')) is null) return "setup.bad.path";
        if (full.Length > 120) return "setup.bad.long";
        foreach (var f in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.System })
            if ((full + "\\").StartsWith(Environment.GetFolderPath(f) + "\\", StringComparison.OrdinalIgnoreCase)) return "setup.bad.path";
        if (File.Exists(full)) return "setup.bad.path";
        try
        {
            if (Directory.Exists(full) && !new Install(full).Exists && Directory.EnumerateFileSystemEntries(full).Any()) return "setup.bad.full";
            var drive = new DriveInfo(Path.GetPathRoot(full)!);
            if (!drive.IsReady) return "setup.bad.path";
            if (drive.AvailableFreeSpace < NeededBytes) return "setup.bad.space";
        }
        catch (UnauthorizedAccessException) { return "setup.bad.denied"; }
        catch (Exception e) when (e is IOException or ArgumentException) { return "setup.bad.path"; }
        return null;
    }

    public static long? Free(string folder)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace; }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException or NotSupportedException) { return null; }
    }

    public void Run(Choices c, Action<Progress> report, CancellationToken cancel)
    {
        if (!HasPayload) throw new SetupException(_t["setup.error.payload"]);
        if (Check(c.Folder) is { } bad) throw new SetupException(_t[bad]);
        var install = new Install(Path.GetFullPath(c.Folder));
        var upgrade = install.Exists;
        var existed = Directory.Exists(install.Root);
        var temp = Path.Combine(Path.GetTempPath(), "bytropolis-kurulum-" + Guid.NewGuid().ToString("N"));
        var clock = Stopwatch.StartNew();
        var total = PayloadBytes + InstalledBytes + PayloadBytes;
        void Tell(string step, long done)
        {
            var f = total > 0 ? Math.Min(0.99, (double)done / total) : 0;
            // Az veriyle tahmin yanıltır; süre ancak anlamlı bir yol alınınca yazılır (W4).
            TimeSpan? left = clock.Elapsed.TotalSeconds > 2 && f is > 0.08 and < 0.97 ? TimeSpan.FromSeconds(clock.Elapsed.TotalSeconds * (1 - f) / f) : null;
            report(new(_t[step], f, left));
        }
        try
        {
            CloseRunning(install);
            Directory.CreateDirectory(temp);
            var payload = Path.Combine(temp, "Kurulum.exe");
            using (var from = Me.GetManifestResourceStream("payload")!)
            using (var to = File.Create(payload))
            {
                var buffer = new byte[1 << 20];
                long done = 0;
                for (int n; (n = from.Read(buffer, 0, buffer.Length)) > 0;)
                {
                    cancel.ThrowIfCancellationRequested();
                    to.Write(buffer, 0, n);
                    Tell("setup.step.unpack", done += n);
                }
            }
            var before = upgrade ? SizeOf(install.Root) : 0;
            using (var p = Process.Start(new ProcessStartInfo(payload, "--silent --installto \"" + install.Root + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = temp })!)
            {
                while (!p.WaitForExit(250))
                {
                    if (cancel.IsCancellationRequested && !upgrade) { p.Kill(); p.WaitForExit(); cancel.ThrowIfCancellationRequested(); }
                    if (!upgrade) Tell("setup.step.copy", PayloadBytes + SizeOf(install.Root));
                    else report(new(_t["setup.step.copy"], null, null));
                }
                if (p.ExitCode != 0 || !File.Exists(install.App)) throw new SetupException(_t.Format("setup.error.install", p.ExitCode));
            }
            if (!upgrade) cancel.ThrowIfCancellationRequested();
            if (!HasWebView)
            {
                report(new(_t["setup.step.webview"], null, null));
                InstallWebView(temp, cancel);
            }
            report(new(_t["setup.step.links"], 0.99, null));
            Integration.StartMenu(install.Root, c.StartMenu);
            Integration.Desktop(install.Root, c.Desktop);
            Integration.ExplorerMenu(install.Root, c.ExplorerMenu, _t["windows.menuText"]);
            Integration.AutoStart(install.Root, c.AutoStart);
            Integration.OwnUninstall(install.Root);
            report(new(_t["setup.step.done"], 1, null));
        }
        catch when (!upgrade)
        {
            report(new(_t["setup.step.undo"], null, null));
            Undo(install, existed);
            throw;
        }
        finally { TryDelete(temp); }
    }

    private void CloseRunning(Install install)
    {
        foreach (var p in install.Running()) { p.CloseMainWindow(); p.WaitForExit(15_000); p.Dispose(); }
        if (install.Running().Count > 0) throw new SetupException(_t["uninstall.running"]);
    }

    /// <summary>Yarım kalan kurulumu geri alır. Klasör kurulumdan önce boş ya da yoktu (Check), içindekiler bizim (W7).</summary>
    private static void Undo(Install install, bool existed)
    {
        Integration.RemoveAll(install.Root);
        Integration.RemoveUninstallEntry(install.Root);
        if (!Directory.Exists(install.Root)) return;
        TryDelete(install.Root);
        if (existed) Directory.CreateDirectory(install.Root);
    }

    private static void TryDelete(string folder)
    {
        for (var i = 0; i < 10 && Directory.Exists(folder); i++)
        {
            try { Directory.Delete(folder, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(300); }
        }
    }

    private static long SizeOf(string folder)
    {
        long sum = 0;
        try { foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories)) sum += f.Length; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return sum;
    }

    // ---- WebView2 (W8) ----
    public static bool HasWebView
    {
        get
        {
            const string id = @"\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
            return new[] { @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node", @"HKEY_LOCAL_MACHINE\SOFTWARE", @"HKEY_CURRENT_USER\Software" }
                .Any(k => Registry.GetValue(k + id, "pv", null) is string { Length: > 0 } v && v != "0.0.0.0");
        }
    }

    private void InstallWebView(string temp, CancellationToken cancel)
    {
        var file = Path.Combine(temp, "MicrosoftEdgeWebview2Setup.exe");
        try { Web.Download(WebViewUrl, file, null, cancel); }
        catch (WebException e) { throw new SetupException(_t["setup.error.webview"] + " " + e.Message); }
        if (!SignedByMicrosoft(file)) throw new SetupException(_t["setup.error.signature"]);
        using var p = Process.Start(new ProcessStartInfo(file, "/silent /install") { UseShellExecute = false })!;
        while (!p.WaitForExit(250)) if (cancel.IsCancellationRequested) { p.Kill(); cancel.ThrowIfCancellationRequested(); }
        if (!HasWebView) throw new SetupException(_t["setup.error.webview"]);
    }

    /// <summary>İmza geçerli ve imzalayan Microsoft mu?</summary>
    internal static bool SignedByMicrosoft(string file)
    {
        if (!Trust.Verify(file)) return false;
        try { using var c = new X509Certificate2(X509Certificate.CreateFromSignedFile(file)); return Regex.IsMatch(c.Subject, @"(^|, )O=Microsoft Corporation(,|$)"); }
        catch (System.Security.Cryptography.CryptographicException) { return false; }
    }
}

/// <summary>Windows'un kendi imza doğrulaması.</summary>
internal static class Trust
{
    public static bool Verify(string file)
    {
        var info = new FileInfoData { Size = Marshal.SizeOf<FileInfoData>(), Path = file };
        var data = new TrustData { Size = Marshal.SizeOf<TrustData>(), Ui = 2, Choice = 1, State = 1 };
        var p = Marshal.AllocHGlobal(info.Size);
        try
        {
            Marshal.StructureToPtr(info, p, false);
            data.File = p;
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            var ok = WinVerifyTrust(new IntPtr(-1), ref action, ref data) == 0;
            data.State = 2;
            WinVerifyTrust(new IntPtr(-1), ref action, ref data);
            return ok;
        }
        finally { Marshal.DestroyStructure<FileInfoData>(p); Marshal.FreeHGlobal(p); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileInfoData { public int Size; public string Path; public IntPtr File, Subject; }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData { public int Size; public IntPtr Policy, Sip; public int Ui, Revocation, Choice; public IntPtr File; public int State; public IntPtr StateData, Url; public int Flags, Context; public IntPtr Signature; }

    [DllImport("wintrust.dll")]
    private static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
}

public sealed record NewerSetup(string Version, string Url, string Sha256);

/// <summary>Yalnız iki adres: bu projenin GitHub sürümleri ve Microsoft'un WebView2 kurucusu.</summary>
public static class Web
{
    private const string Repo = "highlvmami/Bytropolis";

    static Web() => ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;

    /// <summary>Daha yeni sihirbaz varsa bilgisi (W5). Hata olursa null: kurulum internetsiz de sürer.</summary>
    public static NewerSetup? Newer()
    {
        try
        {
            using var r = Open("https://api.github.com/repos/" + Repo + "/releases/latest", 6000);
            using var s = new StreamReader(r.GetResponseStream()!);
            return Parse(s.ReadToEnd(), Installer.Version);
        }
        catch (Exception e) when (e is WebException or IOException or ArgumentException or InvalidOperationException) { return null; }
    }

    internal static NewerSetup? Parse(string json, string mine)
    {
        if (new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 8_000_000 }.DeserializeObject(json) is not Dictionary<string, object> release) return null;
        if (release["tag_name"] is not string tag || !System.Version.TryParse(tag.TrimStart('v'), out var v) || v <= System.Version.Parse(mine)) return null;
        foreach (var a in ((object[])release["assets"]).OfType<Dictionary<string, object>>())
            if (a["name"] is "Bytropolis-Setup.exe" && a["browser_download_url"] is string url && a.TryGetValue("digest", out var d) && d is string digest
                && url.StartsWith("https://github.com/" + Repo + "/releases/download/", StringComparison.Ordinal) && digest.StartsWith("sha256:", StringComparison.Ordinal))
                return new(v.ToString(), url, digest.Substring(7));
        return null;
    }

    public static void Download(string url, string file, Action<double>? report, CancellationToken cancel)
    {
        using var r = Open(url, 30_000);
        if (r.ResponseUri.Scheme != "https") throw new WebException("https değil");
        using var from = r.GetResponseStream()!;
        using var to = File.Create(file);
        var buffer = new byte[1 << 17];
        long done = 0;
        for (int n; (n = from.Read(buffer, 0, buffer.Length)) > 0;)
        {
            cancel.ThrowIfCancellationRequested();
            to.Write(buffer, 0, n);
            done += n;
            if (r.ContentLength > 0) report?.Invoke((double)done / r.ContentLength);
        }
    }

    private static HttpWebResponse Open(string url, int timeout)
    {
        var q = (HttpWebRequest)WebRequest.Create(url);
        q.UserAgent = "Bytropolis-Setup";
        q.Timeout = q.ReadWriteTimeout = timeout;
        return (HttpWebResponse)q.GetResponse();
    }
}
