using System.Text.Json;
using Bytropolis.Core;

namespace Bytropolis.Storage;

/// <summary>Ayarları JSON olarak saklar. Yazma yarıda kesilirse eski dosya sağlam kalır.</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private readonly string _path;
    private readonly Lock _gate = new();

    public SettingsStore(string? path = null)
    {
        _path = path ?? AppPaths.Settings;
        Current = Load();
    }

    public AppSettings Current { get; private set; }
    public event Action<AppSettings>? Changed;

    public void Update(Func<AppSettings, AppSettings> change)
    {
        lock (_gate)
        {
            var next = change(Current);
            if (next == Current) return;
            Write(_path, next);
            Current = next;
        }
        Changed?.Invoke(Current);
    }

    public void Export(string path) => Write(path, Current);

    /// <summary>Dosya geçerli değilse ayarlara dokunmaz ve <see cref="InvalidDataException"/> atar.</summary>
    public void Import(string path)
    {
        AppSettings imported;
        try
        {
            imported = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json) ?? throw new JsonException();
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("Ayar dosyası okunamadı.", e);
        }
        // İçe aktarılan dosya var olan korumayı kaldıramaz, yalnız ekleyebilir.
        Update(now => Sanitize(imported) with { UserProtected = [.. now.UserProtected.Union(imported.UserProtected ?? [], StringComparer.OrdinalIgnoreCase)] });
    }

    private AppSettings Load()
    {
        try
        {
            if (File.Exists(_path)) return Sanitize(JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), Json) ?? new());
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Bozuk ayar uygulamayı açılmaz yapmasın; dosya incelenebilsin diye saklanır.
            try { File.Copy(_path, _path + ".bozuk", overwrite: true); } catch (IOException) { }
        }
        return new();
    }

    private static AppSettings Sanitize(AppSettings s) => s with
    {
        AbandonedDays = Math.Clamp(s.AbandonedDays, 30, 3650),
        SnapshotLimitMb = Math.Clamp(s.SnapshotLimitMb, 10, 10_000),
        SnapshotMinFileMb = Math.Clamp(s.SnapshotMinFileMb, 1, 10_000),
        Excluded = s.Excluded ?? [],
        UserProtected = s.UserProtected ?? [],
        Bookmarks = s.Bookmarks ?? [],
        Badges = s.Badges ?? [],
    };

    private static void Write(string path, AppSettings s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + ".yeni";
        File.WriteAllText(temp, JsonSerializer.Serialize(s, Json));
        File.Move(temp, path, overwrite: true);
    }
}
