using Bytropolis.Core.Rules;
using Bytropolis.Scanning;

namespace Bytropolis.Operations;

public enum Zone { Free, Caution, Forbidden }

/// <param name="Reason">Metin anahtarı.</param>
public readonly record struct ZoneResult(Zone Zone, string Reason)
{
    public static readonly ZoneResult Free = new(Zone.Free, "");
    public bool Allowed => Zone != Zone.Forbidden;
}

/// <summary>
/// Yasak bölgeler (Y1–Y7). Silme ve taşımanın tek karar yeri burasıdır, arayüz atlansa da çalışır.
/// Anlaşılamayan her yol reddedilir.
/// </summary>
public sealed class ProtectionPolicy
{
    private static readonly HashSet<string> RootNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows", "Windows.old", "Program Files", "Program Files (x86)", "ProgramData", "System Volume Information", "$Recycle.Bin", "Recovery", "Boot", "EFI",
        "bootmgr", "BOOTNXT", "BOOTSECT.BAK", "boot.ini", "ntldr", "pagefile.sys", "hiberfil.sys", "swapfile.sys", "DumpStack.log", "DumpStack.log.tmp",
        "$WinREAgent", "$WINDOWS.~BT", "$Windows.~WS", "$SysReset", "$GetCurrent", "Config.Msi", "MSOCache", "Documents and Settings", "PerfLogs", "OneDriveTemp",
    };

    private readonly KnownLocations _at;
    private readonly FolderRules _rules;
    private readonly List<string> _sealed = [];
    private readonly List<string> _exact = [];
    private readonly string[] _user;
    private readonly string _users;

    public ProtectionPolicy(KnownLocations at, FolderRules rules, IEnumerable<string>? userProtected = null)
    {
        (_at, _rules) = (at, rules);
        _sealed.AddRange([at.Windows, .. at.ProgramFolders, at.ProgramData, .. at.Own]);
        _users = Path.GetDirectoryName(at.Profile) ?? at.Profile;
        _exact.AddRange([_users, at.Profile, at.LocalAppData, at.RoamingAppData, at.Profile + @"\AppData", at.Profile + @"\AppData\LocalLow", at.Temp, .. at.ShellFolders]);
        // Korunan yer bir bağsa gösterdiği gerçek klasör de korunur.
        _sealed.AddRange([.. _sealed.Select(RealPath.Target).OfType<string>()]);
        _exact.AddRange([.. _exact.Select(RealPath.Target).OfType<string>()]);
        var user = (userProtected ?? []).Select(p => Normalize(p) ?? "").Where(p => p.Length > 0).ToList();
        _user = [.. user.Concat(user.Select(RealPath.Target).OfType<string>()).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Yalnız yola bakar, diske dokunmaz. Görünüm ve ilk eleme içindir.</summary>
    public ZoneResult ZoneOf(string raw)
    {
        var path = Normalize(raw);
        if (path is null) return Deny("zone.unclear");
        if (path.Length <= 3) return Deny("zone.root");

        var parts = path[3..].Split('\\');
        if (RootNames.Contains(parts[0])) return Deny("zone.system");
        foreach (var s in _sealed)
            if (Covers(s, path) || Covers(path, s)) return Deny(_at.Own.Contains(s) ? "zone.own" : "zone.system");
        foreach (var e in _exact)
            if (Covers(path, e)) return Deny("zone.profile");
        // Başka kullanıcıların profil kökleri de profil köküdür.
        if (string.Equals(Path.GetDirectoryName(path), _users, StringComparison.OrdinalIgnoreCase)) return Deny("zone.profile");
        if (parts[^1].StartsWith("NTUSER.DAT", StringComparison.OrdinalIgnoreCase) || parts[^1].StartsWith("UsrClass.dat", StringComparison.OrdinalIgnoreCase)) return Deny("zone.system");
        foreach (var u in _user)
            if (Covers(u, path) || Covers(path, u)) return Deny("zone.user");

        if (parts.Contains("AppData", StringComparer.OrdinalIgnoreCase) && !_rules.IsInsideCache(path)) return new(Zone.Caution, "zone.appData");
        return ZoneResult.Free;
    }

    /// <summary>Klasör yalnız içinde korunan bir yer olduğu için mi kapalı? Görünüm bunu duvarla çevirmez.</summary>
    public bool OnlyContainsProtected(string raw) =>
        Normalize(raw) is { Length: > 3 } path && !RootNames.Contains(path[3..].Split('\\')[0]) &&
        !_sealed.Concat(_user).Any(s => Covers(s, path));

    /// <summary>
    /// İşlemden hemen önceki kesin denetim. Yolu diskteki gerçek yerine çözer; junction, kısa ad, SUBST ve <c>\\?\</c> ile
    /// koruma atlatılamaz.
    /// </summary>
    public ZoneResult CheckForChange(string raw)
    {
        var first = ZoneOf(raw);
        if (!first.Allowed) return first;
        var path = Normalize(raw)!;
        if (!string.Equals(path, LongPath.Strip(raw).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return Deny("zone.unclear");

        var real = RealPath.Resolve(path);
        if (real is null) return Deny("zone.unclear");
        var second = ZoneOf(real);
        if (!second.Allowed) return second;

        var id = FileProbe.Identify(path);
        if (id is null) return Deny("zone.unclear");
        if ((id.Value.Flags & Core.Model.NodeFlags.Link) != 0) return Deny("zone.link");
        // Başka bir Windows kurulumu: adı ne olursa olsun çekirdek dosyasından tanınır.
        for (var p = real; p is { Length: > 3 }; p = Path.GetDirectoryName(p))
            if (File.Exists(p + @"\System32\ntoskrnl.exe") || File.Exists(p + @"\Windows\System32\ntoskrnl.exe")) return Deny("zone.system");
        return first.Zone >= second.Zone ? first : second;
    }

    /// <summary>Tek biçime getirir. Ağ yolu, aygıt yolu, göreli yol ve veri akışı (dosya:akış) null döner.</summary>
    internal static string? Normalize(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Contains('\0')) return null;
        var path = LongPath.Strip(raw.Replace('/', '\\'));
        if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\' || path.IndexOf(':', 2) >= 0) return null;
        try
        {
            var full = Path.GetFullPath(path);
            if (full.Length <= 3) return path[..3];
            full = full.TrimEnd('\\');
            // Sonunda boşluk ya da nokta olan klasör adını Windows'un farklı katmanları farklı okur.
            return full.Contains(" \\", StringComparison.Ordinal) || full.Contains(".\\", StringComparison.Ordinal) ? null : full;
        }
        catch (Exception e) when (e is ArgumentException or PathTooLongException or NotSupportedException) { return null; }
    }

    /// <summary><paramref name="inner"/> yolu <paramref name="outer"/> ile aynı mı ya da onun içinde mi?</summary>
    private static bool Covers(string outer, string inner) =>
        outer.Length > 0 && inner.StartsWith(outer, StringComparison.OrdinalIgnoreCase) && (inner.Length == outer.Length || inner[outer.Length] == '\\' || outer.EndsWith('\\'));

    private static ZoneResult Deny(string reason) => new(Zone.Forbidden, reason);
}
