#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Bytropolis.Shared;

/// <summary>
/// Güncelleme bekçisinin kısa defteri (G9, G10). Uygulama ile başlatıcı aynı dosyayı okur; bozuk ya da eksik dosya
/// "bekleyen iş yok" demektir. Biçim bilerek basittir: başlatıcı hiçbir kitaplığa bağlı değildir.
/// </summary>
public sealed class GuardState
{
    private readonly string _file;
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

    private GuardState(string folder) { Folder = folder; _file = Path.Combine(folder, "state.txt"); }

    public string Folder { get; }
    public string HealthyMark => Path.Combine(Folder, "healthy");
    public string ClosedMark => Path.Combine(Folder, "closed");
    public string Backup => Path.Combine(Folder, "backup");
    public string PreviousPackage => Path.Combine(Folder, "previous.nupkg");

    /// <summary>İndirilmiş, bir sonraki açılışta kurulacak sürüm.</summary>
    public string? Pending { get => Get("pending"); set => Set("pending", value); }
    public string? PendingFile { get => Get("pendingFile"); set => Set("pendingFile", value); }
    public string? PendingSha256 { get => Get("pendingSha256"); set => Set("pendingSha256", value); }
    /// <summary>Kuruldu ama henüz "sağlıklı açıldım" demedi.</summary>
    public string? Trying { get => Get("trying"); set => Set("trying", value); }
    public string? Previous { get => Get("previous"); set => Set("previous", value); }
    public int FailedStarts { get => int.TryParse(Get("failedStarts"), out var n) ? n : 0; set => Set("failedStarts", value == 0 ? null : value.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
    /// <summary>Geri dönülen sürüm; kullanıcıya bir kez söylenir.</summary>
    public string? RolledBack { get => Get("rolledBack"); set => Set("rolledBack", value); }
    /// <summary>Kurulamayan güncellemenin nedeni; kullanıcıya bir kez söylenir.</summary>
    public string? Problem { get => Get("problem"); set => Set("problem", value); }
    public IReadOnlyList<string> Blocked => (Get("blocked") ?? "").Split([';'], StringSplitOptions.RemoveEmptyEntries);

    public void Block(string version) => Set("blocked", string.Join(";", Blocked.Concat([version]).Distinct()));

    public void ClearPending() => Pending = PendingFile = PendingSha256 = null;

    public static GuardState Load(string folder)
    {
        var s = new GuardState(folder);
        try
        {
            if (!File.Exists(s._file)) return s;
            foreach (var line in File.ReadAllLines(s._file))
                if (line.IndexOf('=') is > 0 and var i) s._values[line.Substring(0, i)] = line.Substring(i + 1);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return s;
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        var temp = _file + ".yeni";
        File.WriteAllLines(temp, _values.Select(v => v.Key + "=" + v.Value));
        if (File.Exists(_file)) File.Replace(temp, _file, null); else File.Move(temp, _file);
    }

    /// <summary>Uygulama penceresi ve sahnesi gerçekten göründü.</summary>
    public static void MarkHealthy(string folder, string version)
    {
        if (Load(folder).Trying is null) return;
        File.WriteAllText(Load(folder).HealthyMark, version);
    }

    /// <summary>Kullanıcı şehir görünmeden kendisi kapattı; bu, bozuk açılış sayılmaz.</summary>
    public static void MarkClosed(string folder)
    {
        var s = Load(folder);
        if (s.Trying is not null) File.WriteAllText(s.ClosedMark, "");
    }

    private string? Get(string key) => _values.TryGetValue(key, out var v) && v.Length > 0 ? v : null;

    private void Set(string key, string? value)
    {
        if (string.IsNullOrEmpty(value)) _values.Remove(key);
        else _values[key] = value!.Replace("\r", " ").Replace("\n", " ");
    }
}
