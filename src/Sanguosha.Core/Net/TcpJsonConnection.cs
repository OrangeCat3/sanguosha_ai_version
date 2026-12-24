using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Sanguosha.Core.Net;

/// <summary>Lengthless JSON-lines transport over a TCP stream. One envelope per line, UTF-8.</summary>
public sealed class TcpJsonConnection : INetworkConnection
{
    private readonly TcpClient _client;
    private readonly StreamReader _reader;
    private readonly StreamWriter _writer;
    private readonly SemaphoreSlim _sendGate = new(1, 1);
    private int _disposed;

    public TcpJsonConnection(TcpClient client)
    {
        _client = client;
        _client.NoDelay = true;
        var stream = client.GetStream();
        _reader = new StreamReader(stream, new UTF8Encoding(false));
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
    }

    public async Task SendAsync(NetEnvelope message, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        await _sendGate.WaitAsync(cancellationToken);
        try
        {
            await _writer.WriteLineAsync(message.ToJson());
        }
        finally
        {
            _sendGate.Release();
        }
    }

    public async Task<NetEnvelope?> ReceiveAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        var line = await _reader.ReadLineAsync(cancellationToken);
        return line is null ? null : NetProtocol.FromJson(line);
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _client.Dispose();
            _sendGate.Dispose();
        }

        return ValueTask.CompletedTask;
    }
}

public sealed class TcpJsonListener : IAsyncDisposable
{
    private readonly TcpListener _listener;

    public TcpJsonListener(int port = 0)
    {
        _listener = new TcpListener(IPAddress.Any, port);
        _listener.Start();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public async Task<TcpJsonConnection> AcceptAsync(CancellationToken cancellationToken = default)
    {
        var client = await _listener.AcceptTcpClientAsync(cancellationToken);
        return new TcpJsonConnection(client);
    }

    public ValueTask DisposeAsync()
    {
        _listener.Stop();
        return ValueTask.CompletedTask;
    }
}

public static class TcpJsonClient
{
    public static async Task<TcpJsonConnection> ConnectAsync(
        string host,
        int port,
        CancellationToken cancellationToken = default)
    {
        var client = new TcpClient();
        await client.ConnectAsync(host, port, cancellationToken);
        return new TcpJsonConnection(client);
    }
}
