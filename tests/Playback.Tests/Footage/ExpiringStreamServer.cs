using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Runwind.Playback.Tests.Footage;

/// <summary>
/// A web server on this machine that serves the small HLS test stream (four segments of a second each) as a
/// signed stream does once its address has expired: the playlist and the first <c>served</c> segments are
/// there, and everything after them is refused with 403.
/// </summary>
internal sealed class ExpiringStreamServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly HashSet<string> _served;
    private readonly Task _serving;

    public ExpiringStreamServer(int served)
    {
        _served = [Playlist, .. Enumerable.Range(0, served).Select(segment => $"segment{segment}.ts")];
        _listener.Start();
        _serving = ServeAsync();
    }

    private const string Playlist = "index.m3u8";

    public Uri Address => new($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/{Playlist}?sig=SECRET-TOKEN");

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        await _serving;
        _stop.Dispose();
    }

    private async Task ServeAsync()
    {
        var answers = new List<Task>();
        try
        {
            while (true)
            {
                answers.Add(AnswerAsync(await _listener.AcceptTcpClientAsync(_stop.Token)));
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // Disposed.
        }

        await Task.WhenAll(answers);
    }

    // One request to a connection: the answer says it is closed after.
    private async Task AnswerAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
                var request = await reader.ReadLineAsync(_stop.Token) ?? string.Empty;
                while (await reader.ReadLineAsync(_stop.Token) is { Length: > 0 })
                {
                }

                // "GET /index.m3u8?sig=… HTTP/1.1"
                var name = request.Split(' ') is [_, var path, ..] ? path.TrimStart('/').Split('?')[0] : string.Empty;
                var body = _served.Contains(name)
                    ? await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "fixtures", "footage", "stream-4s", name), _stop.Token)
                    : null;
                var status = body is null ? "403 Forbidden" : "200 OK";
                await stream.WriteAsync(
                    Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: {body?.Length ?? 0}\r\nConnection: close\r\n\r\n"),
                    _stop.Token);
                if (body is not null)
                {
                    await stream.WriteAsync(body, _stop.Token);
                }
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException)
            {
                // The player hung up, or the test is over.
            }
        }
    }
}
