using System.Threading.Channels;

namespace Sanguosha.Core.Net;

/// <summary>Message transport abstraction: in-memory for tests, TCP for direct-IP play.</summary>
public interface INetworkConnection : IAsyncDisposable
{
    Task SendAsync(NetEnvelope message, CancellationToken cancellationToken = default);

    /// <summary>Returns the next envelope, or null when the peer closed the connection.</summary>
    Task<NetEnvelope?> ReceiveAsync(CancellationToken cancellationToken = default);
}

/// <summary>Two connected in-memory endpoints using channels. Useful for deterministic tests.</summary>
public sealed class InMemoryConnectionPair : IAsyncDisposable
{
    private readonly InMemoryEndpoint _a;
    private readonly InMemoryEndpoint _b;

    private InMemoryConnectionPair()
    {
        var aToB = Channel.CreateUnbounded<NetEnvelope>();
        var bToA = Channel.CreateUnbounded<NetEnvelope>();
        _a = new InMemoryEndpoint(aToB.Writer, bToA.Reader);
        _b = new InMemoryEndpoint(bToA.Writer, aToB.Reader);
    }

    public INetworkConnection A => _a;
    public INetworkConnection B => _b;

    public static InMemoryConnectionPair Create() => new();

    public async ValueTask DisposeAsync()
    {
        await _a.DisposeAsync();
        await _b.DisposeAsync();
    }

    private sealed class InMemoryEndpoint : INetworkConnection
    {
        private readonly ChannelWriter<NetEnvelope> _writer;
        private readonly ChannelReader<NetEnvelope> _reader;
        private bool _disposed;

        public InMemoryEndpoint(ChannelWriter<NetEnvelope> writer, ChannelReader<NetEnvelope> reader)
        {
            _writer = writer;
            _reader = reader;
        }

        public Task SendAsync(NetEnvelope message, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_writer.TryWrite(message))
            {
                throw new InvalidOperationException("Peer connection is closed.");
            }

            return Task.CompletedTask;
        }

        public async Task<NetEnvelope?> ReceiveAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                while (await _reader.WaitToReadAsync(cancellationToken))
                {
                    if (_reader.TryRead(out var message))
                    {
                        return message;
                    }
                }
            }
            catch (ChannelClosedException)
            {
                return null;
            }

            return null;
        }

        public ValueTask DisposeAsync()
        {
            if (!_disposed)
            {
                _disposed = true;
                _writer.TryComplete();
            }

            return ValueTask.CompletedTask;
        }
    }
}
