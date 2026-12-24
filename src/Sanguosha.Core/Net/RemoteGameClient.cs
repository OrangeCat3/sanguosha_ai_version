using System.IO;
using Sanguosha.Core.Decisions;

namespace Sanguosha.Core.Net;

/// <summary>
/// Client-side receive loop. Handles StateView snapshots and DecisionRequest prompts; the host
/// connection stays open for the whole match.
/// </summary>
public sealed class RemoteGameClient : IAsyncDisposable
{
    private readonly TcpJsonConnection _connection;

    private RemoteGameClient(
        TcpJsonConnection connection,
        int playerId,
        string name,
        string reconnectToken,
        int turnTimerSeconds)
    {
        _connection = connection;
        PlayerId = playerId;
        Name = name;
        ReconnectToken = reconnectToken;
        TurnTimerSeconds = Math.Max(0, turnTimerSeconds);
    }

    public int PlayerId { get; }
    public string Name { get; }
    public string ReconnectToken { get; }
    public int TurnTimerSeconds { get; }

    public static async Task<RemoteGameClient> ConnectAsync(
        string host,
        int port,
        string name,
        CancellationToken cancellationToken = default,
        string? generalId = null)
    {
        var connection = await TcpJsonClient.ConnectAsync(host, port, cancellationToken);
        try
        {
            await connection.SendAsync(
                NetProtocol.Create(
                    MessageTypes.Hello,
                    new HelloMessage { Name = name, GeneralId = generalId ?? string.Empty }),
                cancellationToken);
            var envelope = await connection.ReceiveAsync(cancellationToken);
            if (envelope is null)
            {
                throw new IOException("Host closed the connection before Welcome.");
            }

            if (envelope.Type == MessageTypes.Error)
            {
                throw new IOException(envelope.Read<ErrorMessage>()?.Message ?? "The host rejected the join request.");
            }

            if (envelope.Type != MessageTypes.Welcome)
            {
                throw new InvalidDataException($"Expected Welcome, got '{envelope.Type}'.");
            }

            var welcome = envelope.Read<WelcomeMessage>()
                ?? throw new InvalidDataException("Welcome payload was empty.");
            return new RemoteGameClient(
                connection,
                welcome.PlayerId,
                welcome.Name,
                welcome.ReconnectToken ?? string.Empty,
                welcome.TurnTimerSeconds);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>Reconnect handshake: send a saved ReconnectToken and receive Welcome with the same seat.</summary>
    public static async Task<RemoteGameClient> ReconnectAsync(
        string host,
        int port,
        string reconnectToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reconnectToken))
        {
            throw new ArgumentException("A reconnect token is required.", nameof(reconnectToken));
        }

        var connection = await TcpJsonClient.ConnectAsync(host, port, cancellationToken);
        try
        {
            await connection.SendAsync(
                NetProtocol.Create(MessageTypes.Reconnect, new ReconnectMessage { Token = reconnectToken }),
                cancellationToken);
            var envelope = await connection.ReceiveAsync(cancellationToken);
            if (envelope is null)
            {
                throw new IOException("Host closed the connection before Welcome.");
            }

            if (envelope.Type == MessageTypes.Error)
            {
                throw new IOException(envelope.Read<ErrorMessage>()?.Message ?? "The host rejected the reconnect request.");
            }

            if (envelope.Type != MessageTypes.Welcome)
            {
                throw new InvalidDataException($"Expected Welcome, got '{envelope.Type}'.");
            }

            var welcome = envelope.Read<WelcomeMessage>()
                ?? throw new InvalidDataException("Welcome payload was empty.");
            return new RemoteGameClient(
                connection,
                welcome.PlayerId,
                welcome.Name,
                string.IsNullOrEmpty(welcome.ReconnectToken) ? reconnectToken : welcome.ReconnectToken,
                welcome.TurnTimerSeconds);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public async Task RunAsync(
        Func<GameView, Task> onView,
        Func<DecisionRequest, Task<PlayerDecision>> onDecision,
        CancellationToken cancellationToken = default)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var envelope = await _connection.ReceiveAsync(cancellationToken);
            if (envelope is null)
            {
                return;
            }

            switch (envelope.Type)
            {
                case MessageTypes.StateView:
                {
                    var view = envelope.Read<GameView>();
                    if (view is not null)
                    {
                        await onView(view);
                    }

                    break;
                }

                case MessageTypes.DecisionRequest:
                {
                    var request = envelope.Read<DecisionRequest>()
                        ?? throw new InvalidDataException("DecisionRequest payload was empty.");
                    var decision = await onDecision(request);
                    await _connection.SendAsync(
                        NetProtocol.Create(MessageTypes.DecisionResponse, decision),
                        cancellationToken);
                    break;
                }

                case MessageTypes.Error:
                    throw new IOException(envelope.Read<ErrorMessage>()?.Message ?? "Host reported an error.");
            }
        }
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
