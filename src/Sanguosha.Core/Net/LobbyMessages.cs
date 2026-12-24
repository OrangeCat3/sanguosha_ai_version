namespace Sanguosha.Core.Net;

public sealed class HelloMessage
{
    public string Name { get; set; } = string.Empty;
    public string GeneralId { get; set; } = string.Empty;
}

public sealed class WelcomeMessage
{
    public int PlayerId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ReconnectToken { get; set; } = string.Empty;
    /// <summary>出牌/响应读条秒数；0 表示不限时（无读条）。</summary>
    public int TurnTimerSeconds { get; set; }
}

public sealed class ReconnectMessage
{
    public string Token { get; set; } = string.Empty;
}

public sealed class ErrorMessage
{
    public string Message { get; set; } = string.Empty;
}

public sealed class LobbyClient
{
    public required int PlayerId { get; init; }
    public required string Name { get; init; }
    public required INetworkConnection Connection { get; init; }
    public string Token { get; init; } = string.Empty;
    public string GeneralId { get; init; } = string.Empty;
}

/// <summary>Host-side TCP lobby: accepts clients, reads Hello, assigns a seat (1..maxClients) and replies Welcome.</summary>
public sealed class NetworkLobby : IAsyncDisposable
{
    private readonly TcpJsonListener _listener;
    private readonly List<LobbyClient> _clients = [];
    private int _nextPlayerId = 1;

    public NetworkLobby(int port = 0, int maxClients = 4, int turnTimerSeconds = 0)
    {
        if (maxClients < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxClients));
        }

        MaxClients = maxClients;
        TurnTimerSeconds = Math.Max(0, turnTimerSeconds);
        _listener = new TcpJsonListener(port);
    }

    public int Port => _listener.Port;
    public int MaxClients { get; }
    public int TurnTimerSeconds { get; }
    public IReadOnlyList<LobbyClient> Clients => _clients;

    public async Task<LobbyClient> AcceptAsync(CancellationToken cancellationToken = default)
    {
        if (_clients.Count >= MaxClients)
        {
            throw new InvalidOperationException("Lobby is full.");
        }

        var connection = await _listener.AcceptAsync(cancellationToken);
        try
        {
            var envelope = await connection.ReceiveAsync(cancellationToken);
            if (envelope is null || envelope.Type != MessageTypes.Hello)
            {
                throw new InvalidDataException("Expected a Hello message from the joining client.");
            }

            var hello = envelope.Read<HelloMessage>() ?? new HelloMessage();
            var name = string.IsNullOrWhiteSpace(hello.Name) ? $"玩家{_nextPlayerId}" : hello.Name.Trim();
            var client = new LobbyClient
            {
                PlayerId = _nextPlayerId++,
                Name = name,
                Connection = connection,
                Token = Guid.NewGuid().ToString("N"),
                GeneralId = string.IsNullOrWhiteSpace(hello.GeneralId) ? string.Empty : hello.GeneralId.Trim(),
            };
            await connection.SendAsync(
                NetProtocol.Create(
                    MessageTypes.Welcome,
                    new WelcomeMessage
                    {
                        PlayerId = client.PlayerId,
                        Name = client.Name,
                        ReconnectToken = client.Token,
                        TurnTimerSeconds = TurnTimerSeconds,
                    }),
                cancellationToken);
            _clients.Add(client);
            return client;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Accepts a reconnect handshake on the same listener. A valid token maps the new connection to
    /// the original LobbyClient seat (same PlayerId/Name) and returns it with a fresh connection.
    /// Invalid or malformed attempts receive an Error message and are skipped.
    /// </summary>
    public async Task<LobbyClient> AcceptReconnectAsync(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            var connection = await _listener.AcceptAsync(cancellationToken);
            try
            {
                var envelope = await connection.ReceiveAsync(cancellationToken);
                if (envelope is null || envelope.Type != MessageTypes.Reconnect)
                {
                    throw new InvalidDataException("Expected a Reconnect message from the reconnecting client.");
                }

                var token = envelope.Read<ReconnectMessage>()?.Token ?? string.Empty;
                var original = _clients.FirstOrDefault(candidate =>
                    !string.IsNullOrEmpty(candidate.Token) &&
                    string.Equals(candidate.Token, token, StringComparison.Ordinal));
                if (original is null)
                {
                    throw new InvalidOperationException("Invalid or expired reconnect token.");
                }

                await connection.SendAsync(
                    NetProtocol.Create(
                        MessageTypes.Welcome,
                        new WelcomeMessage
                        {
                            PlayerId = original.PlayerId,
                            Name = original.Name,
                            ReconnectToken = original.Token,
                            TurnTimerSeconds = TurnTimerSeconds,
                        }),
                    cancellationToken);
                return new LobbyClient
                {
                    PlayerId = original.PlayerId,
                    Name = original.Name,
                    Connection = connection,
                    Token = original.Token,
                    GeneralId = original.GeneralId,
                };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                await connection.DisposeAsync();
                throw;
            }
            catch (Exception exception)
            {
                try
                {
                    await connection.SendAsync(
                        NetProtocol.Create(
                            MessageTypes.Error,
                            new ErrorMessage { Message = $"Reconnect failed: {exception.Message}" }),
                        cancellationToken);
                }
                catch
                {
                    // Best effort; the client may already be gone.
                }

                await connection.DisposeAsync();
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _listener.DisposeAsync();
        foreach (var client in _clients)
        {
            await client.Connection.DisposeAsync();
        }
    }
}
