using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using Bytropolis.Core;

namespace Bytropolis.App;

/// <summary>Aynı anda tek pencere (A7). İkinci açılış isteğini ilk örneğe iletir.</summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly string _name;
    private readonly CancellationTokenSource _stop = new();

    public SingleInstance(StartOptions options)
    {
        // Veri klasörü başka olan deneme kopyası ayrı sayılır.
        _name = "Bytropolis-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(AppPaths.Data.ToUpperInvariant())))[..12];
        _mutex = new Mutex(true, @"Local\" + _name, out var first);
        IsFirst = first;
        if (!first) Notify(options);
    }

    public bool IsFirst { get; }

    private void Notify(StartOptions options)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", _name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(3000);
            JsonSerializer.Serialize(pipe, options);
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { }
    }

    public void Listen(Action<StartOptions> onRequest) => Task.Run(async () =>
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(_name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync(_stop.Token);
                if (await JsonSerializer.DeserializeAsync<StartOptions>(pipe, cancellationToken: _stop.Token) is { } o) onRequest(o);
            }
            catch (Exception e) when (e is IOException or JsonException or OperationCanceledException) { }
        }
    });

    public void Dispose()
    {
        _stop.Cancel();
        if (IsFirst) _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
