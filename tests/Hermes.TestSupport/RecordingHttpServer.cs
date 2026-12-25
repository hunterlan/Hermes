using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Hermes.TestSupport;

/// <summary>
/// A loopback server that notes every request byte for byte and answers with what the test set for its path (200 and
/// "ok" when nothing is set). Unlike HttpListener it takes any host name, so one server is reached as two hosts:
/// 127.0.0.1 and localhost. The port is claimed by binding to port 0, so nothing can take it first.
/// </summary>
public sealed class RecordingHttpServer : IDisposable
{
    private const string DefaultAnswer = "HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nok";

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<string, string> _answers = new();
    private readonly ConcurrentQueue<RecordedRequest> _requests = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource> _silentPaths = new();

    public RecordingHttpServer()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptAsync);
    }

    public int Port { get; }

    /// <summary>The server's address, without a slash at the end.</summary>
    public string Url => $"http://127.0.0.1:{Port}";

    /// <summary>The same server under another host name.</summary>
    public string OtherHostUrl => $"http://localhost:{Port}";

    /// <summary>Runs after a request is read and before it is answered.</summary>
    public Action? BeforeAnswering { get; set; }

    public IReadOnlyList<RecordedRequest> Requests => [.. _requests];

    /// <summary>Answers <paramref name="path"/> with a status, headers ("Name: value") and an empty body.</summary>
    public void Answer(string path, int status, params string[] headers) =>
        _answers[path] = $"HTTP/1.1 {status} Test\r\n{string.Concat(headers.Select(header => header + "\r\n"))}Content-Length: 0\r\n\r\n";

    /// <summary>
    /// Requests to <paramref name="path"/> are read and never answered. The task completes when the next one has
    /// arrived, so a test can act then instead of after a guessed time.
    /// </summary>
    public Task NeverAnswer(string path)
    {
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _silentPaths[path] = arrived;
        return arrived.Task;
    }

    public void ClearRequests() => _requests.Clear();

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_stop.Token); }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException) { return; }
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var _ = client;
        try
        {
            var stream = client.GetStream();
            while (await ReadRequestAsync(stream) is { } request)
            {
                _requests.Enqueue(request);
                var path = request.Target.Split('?')[0];
                if (_silentPaths.TryGetValue(path, out var arrived))
                {
                    arrived.TrySetResult();
                    await Task.Delay(Timeout.Infinite, _stop.Token);
                }

                BeforeAnswering?.Invoke();
                await stream.WriteAsync(Encoding.ASCII.GetBytes(_answers.GetValueOrDefault(path, DefaultAnswer)), _stop.Token);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or SocketException)
        {
            // The client went away, or the test is over.
        }
    }

    private async Task<RecordedRequest?> ReadRequestAsync(Stream stream)
    {
        var requestLine = await ReadLineAsync(stream);
        if (string.IsNullOrEmpty(requestLine))
        {
            return null;
        }

        var headers = new List<string>();
        while (await ReadLineAsync(stream) is { Length: > 0 } line)
        {
            headers.Add(line);
        }

        var parts = requestLine.Split(' ');
        var request = new RecordedRequest(parts[0], parts[1], headers, "");
        if (request.Header("Transfer-Encoding") is not null)
        {
            return request with { Body = await ReadChunkedBodyAsync(stream) };
        }

        var length = int.Parse(request.Header("Content-Length") ?? "0", CultureInfo.InvariantCulture);
        return request with { Body = await ReadTextAsync(stream, length) };
    }

    private async Task<string> ReadChunkedBodyAsync(Stream stream)
    {
        var body = new StringBuilder();
        while (int.Parse(await ReadLineAsync(stream) ?? "0", NumberStyles.HexNumber, CultureInfo.InvariantCulture) is > 0 and var size)
        {
            body.Append(await ReadTextAsync(stream, size));
            await ReadLineAsync(stream);
        }
        await ReadLineAsync(stream);
        return body.ToString();
    }

    private async Task<string> ReadTextAsync(Stream stream, int length)
    {
        var bytes = new byte[length];
        await stream.ReadExactlyAsync(bytes, _stop.Token);
        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>A line without its line break; null when the client closed the connection.</summary>
    private async Task<string?> ReadLineAsync(Stream stream)
    {
        var line = new StringBuilder();
        var one = new byte[1];
        while (await stream.ReadAsync(one, _stop.Token) > 0)
        {
            if (one[0] == '\n')
            {
                return line.ToString();
            }

            if (one[0] != '\r')
            {
                line.Append((char)one[0]);
            }
        }
        return null;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }
}
