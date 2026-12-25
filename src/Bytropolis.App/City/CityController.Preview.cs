using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using Bytropolis.Core.Model;
using Bytropolis.Scanning;
using Microsoft.Extensions.Logging;

namespace Bytropolis.App.City;

/// <summary>Önizleme (K1) ve şehir turu videosunun kaydı (K5). Dosyayı sahne değil burası okur.</summary>
public sealed partial class CityController
{
    private const long LargestVideo = 400L * 1024 * 1024;
    private readonly BlockingCollection<(int Id, string Path)> _peeks = new(4);
    private MemoryStream? _video;

    private void WirePreview()
    {
        _bridge.On("preview", p => { var id = p.GetProperty("id").GetInt32(); Post("preview", () => Peek(id)); });
        _bridge.On("video", p => TakeVideo(p));
        var thread = new Thread(PeekLoop) { IsBackground = true, Name = "Önizleme", Priority = ThreadPriority.BelowNormal };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    private void Peek(int id)
    {
        if (_demo || _past is not null || _tree is not { } t) return;
        string path;
        lock (t.Gate)
        {
            // Buluttaki dosyaya bakmak onu indirirdi.
            if (!t.IsValid(id) || t.IsDirectory(id) || t.Has(id, NodeFlags.CloudOnly | NodeFlags.Link)) return;
            path = t.PathOf(id);
        }
        // Yavaş bir dosya kuyruğu doldurursa yeni istek bırakılır, şehir beklemez.
        _peeks.TryAdd((id, path));
    }

    private void PeekLoop()
    {
        foreach (var (id, path) in _peeks.GetConsumingEnumerable())
        {
            if (_peeks.Count > 1) continue;
            try
            {
                var text = TextPeek.Read(path);
                var image = text is null && !TextPeek.Knows(path) && Thumbnail.Of(path, 320) is { } b ? Thumbnail.Jpeg(b) : null;
                _bridge.Send("preview", new { id, text, image });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or InvalidOperationException or NotSupportedException or ArgumentException)
            {
                _log.LogDebug("Önizleme alınamadı: {Kind}", e.GetType().Name);
            }
        }
    }

    /// <summary>Video parça parça gelir. Yalnız gerçek MP4 ya da WebM yazılır; adı ve yeri kullanıcı seçer.</summary>
    private void TakeVideo(JsonElement p)
    {
        if (p.GetProperty("first").GetBoolean()) { _video?.Dispose(); _video = new(); }
        if (_video is not { } video) return;
        video.Write(p.GetProperty("data").GetBytesFromBase64());
        if (video.Length > LargestVideo) { video.Dispose(); _video = null; Toast("video.failed", bad: true); return; }
        if (!p.GetProperty("last").GetBoolean()) return;
        _video = null;
        var head = video.GetBuffer().AsSpan(0, (int)Math.Min(12, video.Length));
        var ext = head.Length == 12 && head[4..8].SequenceEqual("ftyp"u8) ? "mp4" : head.StartsWith((ReadOnlySpan<byte>)[0x1A, 0x45, 0xDF, 0xA3]) ? "webm" : null;
        if (ext is null) { video.Dispose(); Toast("video.failed", bad: true); return; }
        System.Windows.Application.Current.Dispatcher.BeginInvoke(() =>
        {
            using var _ = video;
            var d = new Microsoft.Win32.SaveFileDialog { Title = _t["video.save"], Filter = $"Video|*.{ext}", FileName = $"bytropolis-{DateTime.Now:yyyy-MM-dd}.{ext}", DefaultExt = "." + ext };
            if (d.ShowDialog(Owner) != true) return;
            try { using var f = File.Create(d.FileName); video.WriteTo(f); Toast("video.saved"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Toast("error.save", bad: true); }
        });
    }
}
