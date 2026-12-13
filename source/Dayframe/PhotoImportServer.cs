using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;

namespace Dayframe;

public sealed record PhotoImportRequest(string Path);
public sealed record PhotoImportResponse(bool Success, string? SlideId = null, string? Error = null);

/// <summary>Accepts local import requests and lets the running window own all library writes.</summary>
public sealed class PhotoImportServer : IDisposable
{
    public static string DefaultPipeName => $"Dayframe.Import.v1.{Process.GetCurrentProcess().SessionId}";
    private readonly string _pipeName;
    private readonly Dispatcher _dispatcher;
    private readonly Func<string, string> _import;
    private readonly CancellationTokenSource _stopping = new();
    private Task? _listener;

    public PhotoImportServer(Dispatcher dispatcher, Func<string, string> import, string? pipeName = null)
    {
        _dispatcher = dispatcher;
        _import = import;
        _pipeName = pipeName ?? DefaultPipeName;
    }

    public void Start() => _listener ??= Task.Run(ListenAsync);

    private async Task ListenAsync()
    {
        var token = _stopping.Token;
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(token);
                using var reader = new StreamReader(pipe, new UTF8Encoding(false), false, 4096, leaveOpen: true);
                using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true };
                PhotoImportResponse response;
                try
                {
                    var line = await reader.ReadLineAsync(token);
                    if (line is null || line.Length > 65536) throw new InvalidDataException("Invalid import request.");
                    var request = JsonSerializer.Deserialize<PhotoImportRequest>(line);
                    if (request is null || string.IsNullOrWhiteSpace(request.Path) || !Path.IsPathFullyQualified(request.Path))
                        throw new InvalidDataException("Provide an absolute image path.");
                    var id = await _dispatcher.InvokeAsync(() => _import(request.Path));
                    response = new PhotoImportResponse(true, id);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
                catch (Exception ex) { response = new PhotoImportResponse(false, Error: ex.Message); }
                await writer.WriteLineAsync(JsonSerializer.Serialize(response).AsMemory(), token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            catch (IOException) { /* A disconnected client must not stop future requests. */ }
        }
    }

    public void Dispose() => _stopping.Cancel();
}
