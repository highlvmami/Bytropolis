using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bytropolis.Core.Model;
using Bytropolis.Duplicates;
using Microsoft.Extensions.Logging;

namespace Bytropolis.App.City;

/// <summary>Birbirine benzeyen ama aynı olmayan fotoğraflar (T4). Windows'un küçük resimleri karşılaştırılır, hangisinin kalacağını kullanıcı seçer.</summary>
public sealed partial class CityController
{
    private const int SmallestPhoto = 48 * 1024, MostPhotos = 20_000, ShownSimilar = 120;

    private sealed record SimilarPhoto(string Path, long Size, string Thumb);
    private List<List<SimilarPhoto>>? _similar;
    private CancellationTokenSource? _similarStop;
    private (int Done, int Total) _similarAt;

    private void WireSimilar()
    {
        _bridge.On("similarStart", _ => Post("similarStart", StartSimilar));
        _bridge.On("similarCancel", _ => _similarStop?.Cancel());
        _bridge.On("similarAdd", p => { var (g, keep) = (p.GetProperty("group").GetInt32(), p.GetProperty("keep").GetInt32()); Post("similarAdd", () => AddSimilar(g, keep)); });
    }

    private void StartSimilar()
    {
        if (_demo) { Toast("demo.only"); return; }
        if (_tree is not { } tree || _similarStop is not null) return;
        if (_scan is not null && _scan.Tree == tree) { Toast("twins.wait"); return; }
        List<(string Path, long Size)> photos;
        lock (tree.Gate) photos = [.. OwnFiles(tree, i => tree.Category(i) == FileCategory.Image && tree.Logical(i) >= SmallestPhoto).Select(i => (tree.PathOf(i), tree.Logical(i)))];
        photos = [.. photos.Where(f => _policy.ZoneOf(f.Path).Zone == Operations.Zone.Free).OrderByDescending(f => f.Size).Take(MostPhotos)];
        var stop = _similarStop = new();
        (_similar, _similarAt) = (null, (0, photos.Count));
        SendSimilar();
        var thread = new Thread(() =>
        {
            List<List<SimilarPhoto>>? found = null;
            try { found = Compare(photos, stop.Token); }
            catch (OperationCanceledException) { }
            catch (Exception e) { _log.LogError(e, "Benzer fotoğraf araması durdu"); Toast("similar.failed", bad: true); }
            Post("similar-end", () =>
            {
                stop.Dispose();
                if (_similarStop != stop) return;
                (_similar, _similarStop) = (found, null);
                _log.LogInformation("Benzer fotoğraf araması: {Photos} fotoğraf, {Groups} grup", photos.Count, found?.Count ?? -1);
                SendSimilar();
            });
        }) { IsBackground = true, Name = "benzer-arama", Priority = ThreadPriority.BelowNormal };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    private List<List<SimilarPhoto>> Compare(List<(string Path, long Size)> photos, CancellationToken cancel)
    {
        var marks = new PhotoMark?[photos.Count];
        var told = Environment.TickCount64;
        for (var i = 0; i < photos.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            if (Small(photos[i].Path) is { } b)
            {
                var pixels = new byte[b.PixelWidth * b.PixelHeight * 4];
                new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, b.PixelWidth * 4, 0);
                marks[i] = PhotoMark.Of(pixels, b.PixelWidth, b.PixelHeight);
            }
            if (Environment.TickCount64 - told < 300) continue;
            (told, _similarAt) = (Environment.TickCount64, (i + 1, photos.Count));
            SendSimilar();
        }
        // Boyutu bile aynı olanlar büyük olasılıkla birebir kopyadır; onlar İkiz kuleler'in işidir.
        return [.. PhotoMark.Group(marks, cancel).Select(g => g.Select(i => photos[i]).DistinctBy(f => f.Size).ToList()).Where(g => g.Count > 1)
            .OrderByDescending(g => g.Skip(1).Sum(f => f.Size)).Take(ShownSimilar)
            .Select(g => g.Take(24).Select(f => new SimilarPhoto(f.Path, f.Size, Small(f.Path) is { } b ? Thumbnail.Jpeg(b) : "")).ToList())];
    }

    private static BitmapSource? Small(string path)
    {
        try { return Thumbnail.Of(path, 96); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException or InvalidOperationException or NotSupportedException or ArgumentException) { return null; }
    }

    private void StopSimilar() { _similarStop?.Cancel(); (_similar, _similarStop) = (null, null); }

    private void SendSimilar()
    {
        if (!_ready) return;
        if (_similarStop is not null || _similar is not { } groups || _tree is not { } t)
        {
            _bridge.Send("similar", new { state = _similarStop is null ? "idle" : "running", done = _similarAt.Done, total = _similarAt.Total, groups = Array.Empty<object>() });
            return;
        }
        lock (t.Gate)
            _bridge.Send("similar", new
            {
                state = "done", done = 1, total = 1,
                groups = groups.Select((g, key) => (key, files: g.Select(f => (f, id: t.Find(f.Path))).Where(f => f.id > 0).ToList())).Where(g => g.files.Count > 1).Select(g => new
                {
                    g.key, files = g.files.Select((x, i) => new { x.id, name = t.Name(x.id), where = t.PathOf(t.Parent(x.id)), bytes = t.Allocated(x.id), category = (int)t.Category(x.id), files = 1, lastUsed = Ms(t.LastUsed(x.id)), suggested = i == 0, thumb = x.f.Thumb }),
                }),
            });
    }

    private void AddSimilar(int group, int keep)
    {
        if (_tree is not { } t || _similar is not { } groups || group < 0 || group >= groups.Count) return;
        List<int> ids;
        lock (t.Gate) ids = [.. groups[group].Select(f => t.Find(f.Path)).Where(i => i > 0)];
        // Kalacak fotoğraf gruptan olmalı; değilse hiçbir şey eklenmez.
        if (!ids.Remove(keep)) return;
        _basket.Remove(keep);
        var before = _basket.Count;
        AddToBasket(ids);
        if (_basket.Count > before) Toast("twins.added", args: _basket.Count - before);
    }
}
