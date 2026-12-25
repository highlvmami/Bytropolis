using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;

namespace Bytropolis.App.Bridge;

/// <summary>
/// Sahneyle sürümlü mesajlaşma. Sahne yalnız düğüm kimliği yollayabilir; tanınmayan her mesaj reddedilir ve loglanır.
/// </summary>
public sealed class WebBridge(ILogger<WebBridge> log)
{
    public const int Protocol = 1;
    public const string Host = "city.bytropolis.example";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly Dictionary<string, Action<JsonElement, IReadOnlyList<object>>> _handlers = [];
    private CoreWebView2? _web;

    public void On(string type, Action<JsonElement> handler) => _handlers[type] = (p, _) => handler(p);
    public void OnFiles(string type, Action<IReadOnlyList<string>> handler) =>
        _handlers[type] = (_, o) => handler([.. o.OfType<CoreWebView2File>().Select(f => f.Path)]);

    public void Attach(CoreWebView2 web)
    {
        _web = web;
        web.WebMessageReceived += (_, e) =>
        {
            if (!Uri.TryCreate(e.Source, UriKind.Absolute, out var source) || source.Host != Host) return;
            Receive(e.WebMessageAsJson, e.AdditionalObjects ?? []);
        };
    }

    /// <summary>Pencere kapanırken: bundan sonra yollanan her şey sessizce düşer.</summary>
    public void Detach() => _web = null;

    internal bool Receive(string json, IReadOnlyList<object> objects)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var m = doc.RootElement;
            if (m.ValueKind == JsonValueKind.Object && m.TryGetProperty("v", out var v) && v.ValueKind == JsonValueKind.Number && v.GetInt32() == Protocol &&
                m.TryGetProperty("type", out var t) && t.GetString() is { } type && m.TryGetProperty("payload", out var p) && _handlers.TryGetValue(type, out var h))
            {
                h(p.Clone(), objects);
                return true;
            }
            log.LogWarning("Sahneden tanınmayan mesaj reddedildi ({Length} karakter)", json.Length);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            log.LogWarning(e, "Sahneden bozuk mesaj reddedildi");
        }
        return false;
    }

    public void Send(string type, object payload) => OnUi(() => _web?.PostWebMessageAsJson(Envelope(type, payload)));

    /// <summary>Büyük veriyi paylaşımlı bellekle yollar, JSON'a çevirmez.</summary>
    public void SendBuffer(string type, object payload, byte[] data) => OnUi(() =>
    {
        if (_web is null) return;
        using var buffer = _web.Environment.CreateSharedBuffer((ulong)data.Length);
        using (var s = buffer.OpenStream()) s.Write(data, 0, data.Length);
        _web.PostSharedBufferToScript(buffer, CoreWebView2SharedBufferAccess.ReadOnly, Envelope(type, payload));
    });

    private static string Envelope(string type, object payload) => JsonSerializer.Serialize(new { v = Protocol, type, payload }, Json);

    private static void OnUi(Action action)
    {
        var d = System.Windows.Application.Current?.Dispatcher;
        if (d is null || d.HasShutdownStarted) return;
        if (d.CheckAccess()) action(); else d.BeginInvoke(action);
    }
}
