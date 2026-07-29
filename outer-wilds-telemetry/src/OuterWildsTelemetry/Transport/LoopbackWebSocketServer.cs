using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace OuterWildsTelemetry.Transport;

internal sealed class LoopbackWebSocketServer : IDisposable
{
    private readonly int _port;
    private readonly Action<string> _log;
    private readonly Func<IEnumerable<string>> _initialMessages;
    private readonly ConcurrentDictionary<int, TcpClient> _clients =
        new ConcurrentDictionary<int, TcpClient>();
    private readonly ConcurrentQueue<string> _eventMessages =
        new ConcurrentQueue<string>();
    private readonly AutoResetEvent _outboundReady = new AutoResetEvent(false);
    private readonly CancellationTokenSource _stop = new CancellationTokenSource();
    private TcpListener _listener;
    private Task _sendLoop;
    private string _pendingSnapshot;
    private int _clientId;
    private int _queuedEvents;

    public LoopbackWebSocketServer(
        int port,
        Action<string> log,
        Func<IEnumerable<string>> initialMessages = null)
    {
        _port = port;
        _log = log;
        _initialMessages = initialMessages;
    }

    public void Start()
    {
        _listener = new TcpListener(IPAddress.Loopback, _port);
        _listener.Start();
        _ = Task.Run(AcceptLoopAsync);
        _sendLoop = Task.Run(SendLoop);
        _log($"WebSocket telemetry listening on ws://127.0.0.1:{_port}/telemetry/.");
    }

    public void Broadcast(string message)
    {
        if (message.StartsWith("{\"kind\":\"snapshot\"", StringComparison.Ordinal))
        {
            Interlocked.Exchange(ref _pendingSnapshot, message);
        }
        else
        {
            _eventMessages.Enqueue(message);
            var count = Interlocked.Increment(ref _queuedEvents);
            while (count > 128 && _eventMessages.TryDequeue(out _))
            {
                count = Interlocked.Decrement(ref _queuedEvents);
            }
        }

        _outboundReady.Set();
    }

    private void SendLoop()
    {
        while (!_stop.IsCancellationRequested)
        {
            _outboundReady.WaitOne(250);
            while (_eventMessages.TryDequeue(out var telemetryEvent))
            {
                Interlocked.Decrement(ref _queuedEvents);
                SendToClients(telemetryEvent);
            }

            var snapshot = Interlocked.Exchange(ref _pendingSnapshot, null);
            if (snapshot != null)
                SendToClients(snapshot);
        }
    }

    private void SendToClients(string message)
    {
        var frame = Frame(Encoding.UTF8.GetBytes(message));
        foreach (var pair in _clients.ToArray())
        {
            try
            {
                var stream = pair.Value.GetStream();
                lock (pair.Value)
                {
                    stream.Write(frame, 0, frame.Length);
                    stream.Flush();
                }
            }
            catch
            {
                Remove(pair.Key);
            }
        }
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var client = await _listener
                    .AcceptTcpClientAsync()
                    .ConfigureAwait(false);
                _ = CompleteHandshakeAsync(client);
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (Exception exception)
            {
                if (!_stop.IsCancellationRequested)
                    _log($"WebSocket accept failed: {exception.Message}");
            }
        }
    }

    private async Task CompleteHandshakeAsync(TcpClient client)
    {
        try
        {
            client.NoDelay = true;
            var stream = client.GetStream();
            var request = await ReadHeadersAsync(stream).ConfigureAwait(false);
            var firstLine = request.Split(new[] { "\r\n" }, StringSplitOptions.None)[0];
            var key = Header(request, "Sec-WebSocket-Key");
            if (!firstLine.StartsWith("GET /telemetry/", StringComparison.Ordinal)
                || string.IsNullOrWhiteSpace(key))
            {
                client.Dispose();
                return;
            }

            var accept = Convert.ToBase64String(
                SHA1.Create().ComputeHash(
                    Encoding.ASCII.GetBytes(
                        key.Trim() + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            var response =
                "HTTP/1.1 101 Switching Protocols\r\n"
                + "Upgrade: websocket\r\n"
                + "Connection: Upgrade\r\n"
                + $"Sec-WebSocket-Accept: {accept}\r\n\r\n";
            var bytes = Encoding.ASCII.GetBytes(response);
            await stream
                .WriteAsync(bytes, 0, bytes.Length)
                .ConfigureAwait(false);
            var id = Interlocked.Increment(ref _clientId);
            if (_initialMessages != null)
            {
                foreach (var message in _initialMessages())
                {
                    var frame = Frame(Encoding.UTF8.GetBytes(message));
                    await stream
                        .WriteAsync(frame, 0, frame.Length)
                        .ConfigureAwait(false);
                }
            }
            _clients[id] = client;
            _log($"Telemetry client {id} connected from loopback.");
        }
        catch
        {
            client.Dispose();
        }
    }

    private static async Task<string> ReadHeadersAsync(NetworkStream stream)
    {
        var bytes = new List<byte>();
        var buffer = new byte[1];
        while (bytes.Count < 16384)
        {
            var count = await stream
                .ReadAsync(buffer, 0, 1)
                .ConfigureAwait(false);
            if (count == 0)
                break;
            bytes.Add(buffer[0]);
            var length = bytes.Count;
            if (length >= 4
                && bytes[length - 4] == 13
                && bytes[length - 3] == 10
                && bytes[length - 2] == 13
                && bytes[length - 1] == 10)
                break;
        }
        return Encoding.ASCII.GetString(bytes.ToArray());
    }

    private static string Header(string request, string name)
    {
        foreach (var line in request.Split(new[] { "\r\n" }, StringSplitOptions.None))
        {
            if (line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))
                return line.Substring(name.Length + 1).Trim();
        }
        return null;
    }

    private static byte[] Frame(byte[] payload)
    {
        using var stream = new MemoryStream();
        stream.WriteByte(0x81);
        if (payload.Length <= 125)
        {
            stream.WriteByte((byte)payload.Length);
        }
        else if (payload.Length <= ushort.MaxValue)
        {
            stream.WriteByte(126);
            stream.WriteByte((byte)(payload.Length >> 8));
            stream.WriteByte((byte)payload.Length);
        }
        else
        {
            stream.WriteByte(127);
            var length = (ulong)payload.Length;
            for (var shift = 56; shift >= 0; shift -= 8)
                stream.WriteByte((byte)(length >> shift));
        }
        stream.Write(payload, 0, payload.Length);
        return stream.ToArray();
    }

    private void Remove(int id)
    {
        if (_clients.TryRemove(id, out var client))
        {
            client.Dispose();
            _log($"Telemetry client {id} disconnected.");
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _outboundReady.Set();
        _listener?.Stop();
        foreach (var id in _clients.Keys.ToArray())
            Remove(id);
        try
        {
            _sendLoop?.Wait(1000);
        }
        catch
        {
        }
        _outboundReady.Dispose();
        _stop.Dispose();
        _log("WebSocket telemetry stopped.");
    }
}
