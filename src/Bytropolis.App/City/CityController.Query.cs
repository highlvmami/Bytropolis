using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Bytropolis.Core;
using Bytropolis.Core.Model;
using Bytropolis.Core.Rules;
using Bytropolis.Layout;
using Bytropolis.Operations;
using Bytropolis.Scanning;

namespace Bytropolis.App.City;

public sealed partial class CityController
{
    private int _searchTurn;

    private static long Ms(long ticks) => ticks <= 0 ? 0 : new DateTimeOffset(ticks, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static object Row(DiskTree t, int id, string? note = null) => new
    {
        id, name = t.Name(id), where = t.Parent(id) >= 0 ? t.PathOf(t.Parent(id)) : "", bytes = t.Allocated(id), category = t.IsDirectory(id) ? -1 : (int)t.Category(id),
        files = t.FileCount(id), lastUsed = Ms(t.LastUsed(id)), note,
    };

    // ---- Kart ----
    private void SendCard(int id, bool apartment)
    {
        if (Shown is not { } t) return;
        lock (t.Gate)
        {
            if (!t.IsValid(id)) { Toast("card.gone"); return; }
            var path = t.PathOf(id);
            var folder = t.IsDirectory(id);
            var notes = new List<string>();
            var f = t.Flags(id);
            if ((f & NodeFlags.CloudOnly) != 0) notes.Add(_t["mark.cloud"]);
            else if ((f & NodeFlags.CloudSynced) != 0) notes.Add(_t["note.synced"]);
            if ((f & NodeFlags.HardLinkExtra) != 0) notes.Add(_t["mark.hardlink"]);
            if ((f & NodeFlags.Link) != 0) notes.Add(_t["mark.link"]);
            if ((f & NodeFlags.AccessDenied) != 0) notes.Add(_t["mark.fog"]);
            if ((f & NodeFlags.Excluded) != 0) notes.Add(_t["mark.excluded"]);
            for (var n = id; n > 0; n = t.Parent(n))
                if (_rules.Classify(t, n) is { Kind: not FolderKind.Ordinary } rule) { notes.Add(_t[rule.TextKey]); break; }
            if (!folder && (DateTime.UtcNow.Ticks - t.LastUsed(id)) / TimeSpan.TicksPerDay >= _settings.Current.AbandonedDays) notes.Add(_t["mark.abandoned"]);

            long allocated = t.Allocated(id), logical = t.Logical(id);
            var files = t.FileCount(id);
            if (apartment && _index?.Buildings.FirstOrDefault(b => b.Id == id && (b.Flags & CityFlags.Apartment) != 0) is { Count: > 0 } home) (allocated, files) = (home.Size, home.Count);
            var (canAdd, reason) = apartment ? (false, null) : MayAdd(t, id);
            _bridge.Send("card", new
            {
                id, name = id == 0 ? path : t.Name(id), path, folder, apartment, allocated, logical = apartment ? allocated : logical, created = Ms(t.Created(id)), modified = Ms(t.Modified(id)), accessed = Ms(t.Accessed(id)),
                lastUsed = Ms(t.LastUsed(id)), category = (int)t.Category(id), files, app = _owner.Of(path), notes, basket = InBasket(id), canAdd, reason,
                bookmark = _settings.Current.Bookmarks.Any(b => b.Path.Equals(path, StringComparison.OrdinalIgnoreCase)),
            });
        }
    }

    private string? PathForShell(int id)
    {
        if (_demo) { Toast("demo.only"); return null; }
        if (Shown is not { } t) return null;
        string path;
        lock (t.Gate)
        {
            if (!t.IsValid(id)) { Toast("card.gone"); return null; }
            path = t.PathOf(id);
        }
        if (Path.Exists(LongPath.Extend(path))) return path;
        Toast("card.gone");
        return null;
    }

    private void Reveal(int id)
    {
        if (PathForShell(id) is not { } path) return;
        // Dosya çalıştırılmaz: Gezgin yalnız bulunduğu klasörü açıp dosyayı seçer.
        OnSta(() =>
        {
            if (SHParseDisplayName(path, 0, out var item, 0, out _) == 0)
            {
                try { SHOpenFolderAndSelectItems(item, 0, 0, 0); }
                finally { Marshal.FreeCoTaskMem(item); }
            }
            else if (Path.GetDirectoryName(path) is { } folder) Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { folder } });
        });
    }

    private void Properties(int id)
    {
        if (PathForShell(id) is { } path) System.Windows.Application.Current.Dispatcher.BeginInvoke(() => SHObjectProperties(Owner is null ? 0 : new System.Windows.Interop.WindowInteropHelper(Owner).Handle, 2, path, null));
    }

    private void CopyPath(int id)
    {
        if (Shown is not { } t) return;
        string path;
        lock (t.Gate) path = t.IsValid(id) ? t.PathOf(id) : "";
        if (path.Length == 0) return;
        System.Windows.Application.Current.Dispatcher.BeginInvoke(() =>
        {
            try { System.Windows.Clipboard.SetText(path); Toast("card.copied"); }
            catch (COMException) { Toast("error.clipboard", bad: true); }
        });
    }

    internal static void OnSta(Action action)
    {
        var thread = new Thread(() => { try { action(); } catch (Exception e) { Serilog.Log.Warning(e, "Kabuk işlemi başarısız"); } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, nint context, out nint item, uint attributes, out uint result);

    [DllImport("shell32.dll")]
    private static extern int SHOpenFolderAndSelectItems(nint folder, uint count, nint items, uint flags);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SHObjectProperties(nint window, uint type, string name, string? page);

    // ---- Listeler ----
    private void SendLists()
    {
        if (Shown is not { } t) return;
        lock (t.Gate)
        {
            var now = DateTime.UtcNow.Ticks;
            var old = TimeSpan.TicksPerDay * _settings.Current.AbandonedDays;
            var waste = new List<(int Id, string Key)>();
            var denied = new List<int>();
            foreach (var id in t.Walk(_root))
            {
                if (!t.IsDirectory(id)) continue;
                if (t.Has(id, NodeFlags.AccessDenied)) denied.Add(id);
                // Üst klasörü zaten listede olan alt klasör yeniden yazılmaz.
                if (t.Allocated(id) > 0 && _rules.Classify(t, id) is { Kind: not FolderKind.Ordinary } r && !Above(t, id)) waste.Add((id, r.TextKey));
            }
            _bridge.Send("lists", new
            {
                files = TreeQuery.Largest(t, _root, 100, i => !t.IsDirectory(i)).Select(i => Row(t, i)),
                folders = TreeQuery.Largest(t, _root, 100, t.IsDirectory).Select(i => Row(t, i)),
                types = TreeQuery.ByCategory(t, _root).Select((c, i) => new { category = i, bytes = c.Bytes, files = c.Files }).Where(c => c.files > 0).OrderByDescending(c => c.bytes),
                waste = waste.OrderByDescending(w => t.Allocated(w.Id)).Take(200).Select(w => Row(t, w.Id, _t[w.Key])),
                abandoned = TreeQuery.Largest(t, _root, 100, i => !t.IsDirectory(i) && t.LastUsed(i) > 0 && now - t.LastUsed(i) >= old && ZoneIn(t, i) != Zone.Forbidden).Select(i => Row(t, i)),
                denied = denied.Take(300).Select(i => Row(t, i)),
            });
        }
    }

    private Zone ZoneIn(DiskTree t, int id)
    {
        for (var n = id; n >= 0; n = t.Parent(n))
            if (t.IsDirectory(n) && (TagOf(t, n) & CityFlags.Protected) != 0) return Zone.Forbidden;
        return _demo ? Zone.Free : _policy.ZoneOf(t.PathOf(id)).Zone;
    }

    private bool Above(DiskTree t, int id)
    {
        for (var n = t.Parent(id); n > 0; n = t.Parent(n)) if (_rules.Classify(t, n).Kind != FolderKind.Ordinary) return true;
        return false;
    }

    // ---- Arama ----
    private SearchFilter ReadFilter(JsonElement p) => new()
    {
        Text = p.GetProperty("text").GetString() ?? "", Categories = p.GetProperty("categories").EnumerateArray().Select(c => c.GetInt32()).ToHashSet(),
        MinBytes = (long)p.GetProperty("minBytes").GetDouble(), OlderDays = p.GetProperty("olderDays").GetInt32(), NewerDays = p.GetProperty("newerDays").GetInt32(),
        Root = p.GetProperty("here").GetBoolean() ? _root : 0,
    };

    private void Search(SearchFilter f)
    {
        if (Shown is not { } t || _index is not { } index) return;
        lock (t.Gate)
        {
            var found = TreeQuery.Search(t, t.IsValid(f.Root) ? f : f with { Root = 0 }, DateTime.UtcNow);
            var buildings = new HashSet<int>();
            long bytes = 0;
            foreach (var id in found)
            {
                if (!t.IsDirectory(id)) bytes += t.Allocated(id);
                if (index.Find(t, id) is >= 0 and var b) buildings.Add(b);
            }
            found.Sort((a, b) => t.Allocated(b).CompareTo(t.Allocated(a)));
            _bridge.Send("search", new { buildings, rows = found.Take(200).Select(i => Row(t, i)), total = found.Count, bytes, active = f.IsActive });
        }
    }

    // ---- Yer imleri ----
    private void ToggleBookmark(int id)
    {
        if (_demo || Shown is not { } t) return;
        string path, name;
        lock (t.Gate)
        {
            if (!t.IsValid(id)) return;
            (path, name) = (t.PathOf(id), t.Name(id));
        }
        _settings.Update(s => s with
        {
            Bookmarks = s.Bookmarks.Any(b => b.Path.Equals(path, StringComparison.OrdinalIgnoreCase))
                ? [.. s.Bookmarks.Where(b => !b.Path.Equals(path, StringComparison.OrdinalIgnoreCase))]
                : [.. s.Bookmarks, new Bookmark(path, name)],
        });
        SendCard(id, false);
    }

    private void GoBookmark(int index)
    {
        if (index < 0 || index >= _settings.Current.Bookmarks.Count) return;
        var path = _settings.Current.Bookmarks[index].Path;
        var id = -1;
        if (Shown is { } t) lock (t.Gate) id = t.Find(path);
        if (id >= 0) Focus(id); else OpenPath(path);
    }

    private void SaveImage(byte[] png)
    {
        // Yalnız gerçek PNG yazılır, adı ve yeri kullanıcı seçer.
        if (png.Length < 8 || png[0] != 0x89 || png[1] != 0x50) return;
        var d = new Microsoft.Win32.SaveFileDialog { Title = _t["photo.cityCard"], Filter = "PNG|*.png", FileName = $"bytropolis-{DateTime.Now:yyyy-MM-dd}.png", DefaultExt = ".png" };
        if (d.ShowDialog(Owner) != true) return;
        try { File.WriteAllBytes(d.FileName, png); Toast("photo.saved"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Toast("error.save", bad: true); }
    }
}
