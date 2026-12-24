using System.IO;
using Sanguosha.Core.Decisions;

namespace Sanguosha.Core.Net;

/// <summary>
/// Host-side IPlayerAgent backed by a remote connection. A background receive loop waits for
/// DecisionResponse envelopes for the single outstanding request; other message types are ignored
/// by this agent (the host's send side is free to push StateView snapshots on the same connection).
/// When constructed with allowReconnect=true, a disconnect leaves the outstanding request pending
/// and ReplaceConnectionAsync retries it on the new connection.
/// </summary>
public sealed class RemotePlayerAgent : IPlayerAgent, IAsyncDisposable
{
    private readonly bool _allowReconnect;
    private readonly object _gate = new();
    private CancellationTokenSource _connectionCts = new();
    private Task _receiveLoop;
    private INetworkConnection? _connection;
    private TaskCompletionSource<PlayerDecision>? _pending;
    private NetEnvelope? _pendingRequest;
    private Exception? _closedException;
    private bool _connected;
    private int _generation;
    private int _disposed;

    public RemotePlayerAgent(INetworkConnection connection, bool allowReconnect = false)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _allowReconnect = allowReconnect;
        _connected = true;
        _receiveLoop = Task.Run(StartInitialLoop);
    }

    private Task StartInitialLoop() =>
        ReceiveLoopAsync(_connection!, _connectionCts.Token, generation: 0);

    public async ValueTask<PlayerDecision> DecideAsync(
        DecisionRequest request,
        CancellationToken cancellationToken = default)
    {
        TaskCompletionSource<PlayerDecision> completion;
        var envelope = NetProtocol.Create(MessageTypes.DecisionRequest, request);
        INetworkConnection? connection;
        bool connected;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if (!_allowReconnect && _closedException is not null)
            {
                throw new IOException("Remote player is disconnected.", _closedException);
            }

            if (_pending is not null)
            {
                throw new InvalidOperationException("Only one decision may be pending for a remote player at a time.");
            }

            completion = new TaskCompletionSource<PlayerDecision>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending = completion;
            _pendingRequest = envelope;
            connection = _connection;
            connected = _connected;
        }

        try
        {
            if (connected && connection is not null)
            {
                try
                {
                    await connection.SendAsync(envelope, cancellationToken);
                }
                catch (Exception) when (_allowReconnect)
                {
                    // The peer may have dropped just before this send. Keep the request pending so
                    // ReplaceConnectionAsync can resend it after the client reconnects.
                }
            }

            using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
            return await completion.Task;
        }
        catch
        {
            lock (_gate)
            {
                if (ReferenceEquals(_pending, completion))
                {
                    _pending = null;
                    _pendingRequest = null;
                }
            }

            throw;
        }
    }

    /// <summary>
    /// Attach a new connection to the same remote seat. The old receive loop is cancelled, the old
    /// connection is disposed, and the outstanding DecisionRequest (if any) is resent on the new
    /// connection so the host engine can continue where it stopped.
    /// </summary>
    public async ValueTask ReplaceConnectionAsync(
        INetworkConnection newConnection,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(newConnection);
        if (!_allowReconnect)
        {
            throw new InvalidOperationException("Reconnect is not enabled for this RemotePlayerAgent.");
        }

        CancellationTokenSource oldCts;
        INetworkConnection? oldConnection;
        Task oldLoop;
        int generation;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            _generation++;
            generation = _generation;
            oldCts = _connectionCts;
            oldConnection = _connection;
            oldLoop = _receiveLoop;
            _connection = newConnection;
            _connectionCts = new CancellationTokenSource();
            _connected = true;
            _closedException = null;
        }

        oldCts.Cancel();
        if (oldConnection is not null)
        {
            try
            {
                await oldConnection.DisposeAsync();
            }
            catch
            {
                // The old connection is already broken; replacement must still proceed.
            }
        }

        try
        {
            await oldLoop;
        }
        catch
        {
            // Old loop failures belong to the replaced connection.
        }

        oldCts.Dispose();
        NetEnvelope? pendingEnvelope;
        lock (_gate)
        {
            pendingEnvelope = _pendingRequest;
        }

        if (pendingEnvelope is not null)
        {
            await newConnection.SendAsync(pendingEnvelope, cancellationToken);
        }

        var loop = ReceiveLoopAsync(newConnection, _connectionCts.Token, generation);
        lock (_gate)
        {
            _receiveLoop = loop;
        }
    }

    private async Task ReceiveLoopAsync(
        INetworkConnection connection,
        CancellationToken cancellationToken,
        int generation)
    {
        Exception? failure = null;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var envelope = await connection.ReceiveAsync(cancellationToken);
                if (envelope is null)
                {
                    break;
                }

                if (envelope.Type != MessageTypes.DecisionResponse)
                {
                    continue;
                }

                var decision = envelope.Read<PlayerDecision>()
                    ?? throw new InvalidDataException("DecisionResponse payload was empty.");
                TaskCompletionSource<PlayerDecision>? completion;
                lock (_gate)
                {
                    if (generation != _generation)
                    {
                        continue; // A late response from a replaced connection.
                    }

                    completion = _pending;
                    _pending = null;
                    _pendingRequest = null;
                }

                completion?.TrySetResult(decision);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal disposal or connection replacement path.
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        lock (_gate)
        {
            if (generation != _generation || _disposed != 0)
            {
                return;
            }

            _connected = false;
            if (_allowReconnect)
            {
                // Keep the pending request alive; a reconnect will resend it.
                return;
            }

            _closedException = new IOException("Remote player disconnected.", failure);
            _pending?.TrySetException(_closedException);
            _pending = null;
            _pendingRequest = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        CancellationTokenSource cts;
        INetworkConnection? connection;
        Task loop;
        lock (_gate)
        {
            cts = _connectionCts;
            connection = _connection;
            loop = _receiveLoop;
            _pending?.TrySetException(new IOException("Remote player agent was disposed."));
            _pending = null;
            _pendingRequest = null;
        }

        cts.Cancel();
        if (connection is not null)
        {
            await connection.DisposeAsync();
        }

        try
        {
            await loop;
        }
        catch
        {
            // The loop reports failures to pending callers and exit is best-effort.
        }

        cts.Dispose();
    }
}
