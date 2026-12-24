using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Net;

/// <summary>
/// Host-authoritative match session. Remote seats are driven by RemotePlayerAgent over their TCP
/// connection; every agent call first broadcasts a per-viewer filtered StateView to every client.
/// </summary>
public sealed class HostedGameSession : IAsyncDisposable
{
    private readonly Dictionary<int, INetworkConnection> _connections;
    private readonly Dictionary<int, RemotePlayerAgent> _remoteAgents = [];

    public HostedGameSession(
        GameSetup setup,
        IReadOnlyDictionary<int, IPlayerAgent> hostAgents,
        IReadOnlyDictionary<int, INetworkConnection> connections)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(hostAgents);
        ArgumentNullException.ThrowIfNull(connections);
        _connections = new Dictionary<int, INetworkConnection>(connections);

        var agents = new Dictionary<int, IPlayerAgent>();
        for (var seat = 0; seat < setup.Players.Count; seat++)
        {
            IPlayerAgent inner;
            if (connections.TryGetValue(seat, out var connection))
            {
                var remote = new RemotePlayerAgent(connection, allowReconnect: true);
                _remoteAgents[seat] = remote;
                inner = remote;
            }
            else if (hostAgents.TryGetValue(seat, out var hostAgent))
            {
                inner = hostAgent;
            }
            else
            {
                throw new ArgumentException($"No agent or connection for seat {seat}.", nameof(hostAgents));
            }

            agents[seat] = new BroadcastThenDecideAgent(this, inner);
        }

        Engine = new GameEngine(setup, agents);
    }

    public GameEngine Engine { get; }

    /// <summary>
    /// Raised on whatever thread the engine is running on, immediately before any agent is asked
    /// for a decision (and before the filtered views for that decision are broadcast).
    /// Host UIs should marshal to their main thread.
    /// </summary>
    public event Action? DecisionRequested;

    /// <summary>Pushes one filtered snapshot per remote seat. Hosts call this before asking for decisions and at game end.</summary>
    public async Task BroadcastViewsAsync(CancellationToken cancellationToken = default)
    {
        foreach (var (playerId, connection) in _connections.ToArray())
        {
            var view = GameViewBuilder.Create(Engine.State, playerId);
            try
            {
                await connection.SendAsync(
                    NetProtocol.Create(MessageTypes.StateView, view),
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // The peer may be temporarily disconnected. Its RemotePlayerAgent keeps waiting
                // for a reconnect, and the next broadcast after reconnect will carry a fresh view.
            }
        }
    }

    /// <summary>
    /// Replace a remote seat's connection (reconnect). The outstanding DecisionRequest, if any, is
    /// resent on the new connection by RemotePlayerAgent, and a fresh filtered view is pushed.
    /// </summary>
    public async Task ReconnectAsync(
        int playerId,
        INetworkConnection newConnection,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(newConnection);
        if (!_remoteAgents.TryGetValue(playerId, out var agent))
        {
            throw new InvalidOperationException($"Seat {playerId} is not a remote seat in this session.");
        }

        await agent.ReplaceConnectionAsync(newConnection, cancellationToken);
        _connections[playerId] = newConnection;
        var view = GameViewBuilder.Create(Engine.State, playerId);
        await newConnection.SendAsync(
            NetProtocol.Create(MessageTypes.StateView, view),
            cancellationToken);
    }

    /// <summary>
    /// Best-effort notification used by the host UI before leaving a running match: every remote
    /// client receives an Error message (shown as "host left") instead of a silent TCP close.
    /// </summary>
    public async Task NotifyHostLeavingAsync(
        string message = "房主已离开对局。",
        CancellationToken cancellationToken = default)
    {
        foreach (var (_, connection) in _connections.ToArray())
        {
            try
            {
                await connection.SendAsync(
                    NetProtocol.Create(MessageTypes.Error, new ErrorMessage { Message = message }),
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // The peer may already be disconnected; best effort notification only.
            }
        }
    }

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await Engine.RunOpeningLuckCardsAsync(cancellationToken);
            await BroadcastViewsAsync(cancellationToken);
            while (Engine.State.Winner == GameWinner.None)
            {
                await Engine.PlayTurnAsync(cancellationToken);
            }
        }
        finally
        {
            await BroadcastViewsAsync(cancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var agent in _remoteAgents.Values)
        {
            await agent.DisposeAsync();
        }

        _remoteAgents.Clear();
    }

    private sealed class BroadcastThenDecideAgent : IPlayerAgent
    {
        private readonly HostedGameSession _session;
        private readonly IPlayerAgent _inner;

        public BroadcastThenDecideAgent(HostedGameSession session, IPlayerAgent inner)
        {
            _session = session;
            _inner = inner;
        }

        public async ValueTask<PlayerDecision> DecideAsync(
            DecisionRequest request,
            CancellationToken cancellationToken = default)
        {
            _session.DecisionRequested?.Invoke();
            await _session.BroadcastViewsAsync(cancellationToken);
            return await _inner.DecideAsync(request, cancellationToken);
        }
    }
}
