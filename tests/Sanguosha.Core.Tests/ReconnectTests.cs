using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Net;

namespace Sanguosha.Core.Tests;

public class ReconnectTests
{
    [Fact]
    public async Task Lobby_carries_the_chosen_general_id_through_hello_and_reconnect()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var lobby = new NetworkLobby(0);
        var connectTask = RemoteGameClient.ConnectAsync(
            "127.0.0.1", lobby.Port, "选将测试", timeout.Token, "zhangfei");
        var accepted = await lobby.AcceptAsync(timeout.Token);
        await using var client = await connectTask;
        Assert.Equal("zhangfei", accepted.GeneralId);

        var reconnectTask = RemoteGameClient.ReconnectAsync(
            "127.0.0.1", lobby.Port, client.ReconnectToken, timeout.Token);
        var resumed = await lobby.AcceptReconnectAsync(timeout.Token);
        await using var second = await reconnectTask;
        Assert.Equal("zhangfei", resumed.GeneralId);
        Assert.Equal(accepted.PlayerId, resumed.PlayerId);
    }

    [Fact]
    public async Task Real_tcp_session_survives_a_disconnect_mid_decision_and_resumes_after_reconnect()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        await using var lobby = new NetworkLobby(0);

        // Join normally over TCP and complete the Welcome handshake.
        await using var firstConnection = await TcpJsonClient.ConnectAsync(
            "127.0.0.1", lobby.Port, timeout.Token);
        await firstConnection.SendAsync(
            NetProtocol.Create(MessageTypes.Hello, new HelloMessage { Name = "断线重连测试" }),
            timeout.Token);
        var accepted = await lobby.AcceptAsync(timeout.Token);
        var firstWelcomeEnvelope = await firstConnection.ReceiveAsync(timeout.Token);
        Assert.NotNull(firstWelcomeEnvelope);
        var firstWelcome = firstWelcomeEnvelope!.Read<WelcomeMessage>()!;
        Assert.Equal(1, firstWelcome.PlayerId);
        Assert.False(string.IsNullOrEmpty(firstWelcome.ReconnectToken));
        Assert.Equal(1, accepted.PlayerId);

        var setup = new GameSetup
        {
            Players =
            [
                new PlayerSetup("主机·孙权", "sunquan"),
                new PlayerSetup("远程小明", "caocao"),
                new PlayerSetup("电脑·刘备", "liubei"),
                new PlayerSetup("电脑·关羽", "guanyu"),
                new PlayerSetup("电脑·貂蝉", "diaochan"),
            ],
            Deck = ClassicDeck.CreateMilitaryStruggleDeck(),
            Seed = 12345,
            FixedIdentities =
            [
                Identity.Rebel, Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Renegade,
            ],
        };
        var hostAgents = new Dictionary<int, IPlayerAgent>
        {
            [0] = new AutoAgent(),
            [2] = new AutoAgent(),
            [3] = new AutoAgent(),
            [4] = new AutoAgent(),
        };
        await using var session = new HostedGameSession(
            setup,
            hostAgents,
            new Dictionary<int, INetworkConnection> { [1] = accepted.Connection });
        Assert.Equal(1, session.Engine.State.CurrentPlayerId);

        var turnTask = Task.Run(() => session.Engine.PlayTurnAsync(timeout.Token));

        // Read host messages until the remote seat is asked for its first decision, then vanish.
        NetEnvelope? firstRequestEnvelope = null;
        while (firstRequestEnvelope is null)
        {
            var envelope = await firstConnection.ReceiveAsync(timeout.Token);
            Assert.NotNull(envelope);
            if (envelope!.Type == MessageTypes.DecisionRequest)
            {
                firstRequestEnvelope = envelope;
            }
        }

        Assert.False(turnTask.IsCompleted);
        await firstConnection.DisposeAsync(); // simulate network drop before sending any response
        await Task.Delay(80, timeout.Token);
        Assert.False(turnTask.IsCompleted); // the host keeps the pending request

        // Reconnect over a brand-new TCP connection with the token from Welcome.
        await using var secondConnection = await TcpJsonClient.ConnectAsync(
            "127.0.0.1", lobby.Port, timeout.Token);
        await secondConnection.SendAsync(
            NetProtocol.Create(
                MessageTypes.Reconnect,
                new ReconnectMessage { Token = firstWelcome.ReconnectToken }),
            timeout.Token);
        var resumeTask = lobby.AcceptReconnectAsync(timeout.Token);
        var secondWelcomeEnvelope = await secondConnection.ReceiveAsync(timeout.Token);
        Assert.NotNull(secondWelcomeEnvelope);
        var secondWelcome = secondWelcomeEnvelope!.Read<WelcomeMessage>()!;
        Assert.Equal(1, secondWelcome.PlayerId);
        Assert.Equal(firstWelcome.ReconnectToken, secondWelcome.ReconnectToken);
        var resumed = await resumeTask;
        Assert.Equal(1, resumed.PlayerId);

        await session.ReconnectAsync(resumed.PlayerId, resumed.Connection, timeout.Token);

        // Keep answering all following decisions on the new connection until the turn completes.
        using var responderCts = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        var responded = 0;
        var responderTask = Task.Run(async () =>
        {
            while (!responderCts.IsCancellationRequested)
            {
                NetEnvelope? envelope;
                try
                {
                    envelope = await secondConnection.ReceiveAsync(responderCts.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                if (envelope is null)
                {
                    break;
                }

                if (envelope.Type != MessageTypes.DecisionRequest)
                {
                    continue;
                }

                var request = envelope.Read<DecisionRequest>()
                    ?? throw new InvalidDataException("DecisionRequest payload was empty.");
                await secondConnection.SendAsync(
                    NetProtocol.Create(MessageTypes.DecisionResponse, AutoDecide(request)),
                    responderCts.Token);
                responded++;
            }
        });

        await turnTask.WaitAsync(TimeSpan.FromSeconds(15));
        responderCts.Cancel();
        try
        {
            await responderTask.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (OperationCanceledException)
        {
            // Expected when the responder is stopped after the turn finished.
        }

        Assert.Equal(1, session.Engine.State.TurnNumber);
        Assert.True(session.Engine.State.CurrentPlayerId == 2 || session.Engine.State.Winner != GameWinner.None);
        Assert.True(responded >= 1); // at least the resent request (and possibly more) was answered
    }

    [Fact]
    public async Task Lobby_issues_a_reconnect_token_and_a_new_tcp_connection_can_resume_the_same_seat()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var lobby = new NetworkLobby(0);
        var connectTask = RemoteGameClient.ConnectAsync("127.0.0.1", lobby.Port, "重连测试", timeout.Token);
        var accepted = await lobby.AcceptAsync(timeout.Token);
        await using var firstClient = await connectTask;
        Assert.False(string.IsNullOrEmpty(firstClient.ReconnectToken));
        Assert.Equal(accepted.Token, firstClient.ReconnectToken);

        var reconnectTask = RemoteGameClient.ReconnectAsync(
            "127.0.0.1", lobby.Port, firstClient.ReconnectToken, timeout.Token);
        var resumed = await lobby.AcceptReconnectAsync(timeout.Token);
        await using var secondClient = await reconnectTask;

        Assert.Equal(accepted.PlayerId, resumed.PlayerId);
        Assert.Equal(accepted.Name, resumed.Name);
        Assert.Equal(accepted.Token, resumed.Token);
        Assert.Equal(accepted.PlayerId, secondClient.PlayerId);
        Assert.Equal(firstClient.ReconnectToken, secondClient.ReconnectToken);
    }

    [Fact]
    public async Task Remote_agent_keeps_pending_request_and_resends_it_on_the_new_connection()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var first = InMemoryConnectionPair.Create();
        await using var remote = new RemotePlayerAgent(first.A, allowReconnect: true);
        DecisionRequest request = new ChooseOptionRequest
        {
            PlayerId = 1,
            Prompt = "是否发动技能？",
            Options = [new DecisionOption("yes", "发动"), new DecisionOption("no", "不发动")],
        };

        var decisionTask = remote.DecideAsync(request, timeout.Token).AsTask();
        var initial = await first.B.ReceiveAsync(timeout.Token);
        Assert.NotNull(initial);
        Assert.Equal(MessageTypes.DecisionRequest, initial!.Type);

        await first.B.DisposeAsync(); // simulate the remote client dropping
        await Task.Delay(50, timeout.Token);
        Assert.False(decisionTask.IsCompleted);

        await using var second = InMemoryConnectionPair.Create();
        await remote.ReplaceConnectionAsync(second.A, timeout.Token);
        var resent = await second.B.ReceiveAsync(timeout.Token);
        Assert.NotNull(resent);
        Assert.Equal(MessageTypes.DecisionRequest, resent!.Type);
        var decoded = Assert.IsType<ChooseOptionRequest>(resent.Read<DecisionRequest>());
        Assert.Equal("是否发动技能？", decoded.Prompt);
        Assert.Equal(new[] { "yes", "no" }, decoded.Options.Select(option => option.Id).ToArray());

        await second.B.SendAsync(NetProtocol.Create(
            MessageTypes.DecisionResponse,
            new PlayerDecision { OptionId = "yes", Canceled = false }));
        var decision = await decisionTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("yes", decision.OptionId);
    }

    [Fact]
    public async Task Hosted_session_can_replace_a_remote_connection_and_push_views_to_it()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var setup = new GameSetup
        {
            Players =
            [
                new PlayerSetup("主机·孙权", "sunquan"),
                new PlayerSetup("远程小明", "caocao"),
                new PlayerSetup("电脑·刘备", "liubei"),
                new PlayerSetup("电脑·关羽", "guanyu"),
                new PlayerSetup("电脑·貂蝉", "diaochan"),
            ],
            Deck = ClassicDeck.CreateMilitaryStruggleDeck(),
            Seed = 12345,
            FixedIdentities =
            [
                Identity.Rebel, Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Renegade,
            ],
        };
        var hostAgents = new Dictionary<int, IPlayerAgent>
        {
            [0] = new PickFirstAgent(),
            [2] = new PickFirstAgent(),
            [3] = new PickFirstAgent(),
            [4] = new PickFirstAgent(),
        };
        await using var first = InMemoryConnectionPair.Create();
        await using var second = InMemoryConnectionPair.Create();
        await using var session = new HostedGameSession(
            setup,
            hostAgents,
            new Dictionary<int, INetworkConnection> { [1] = first.A });

        await session.BroadcastViewsAsync(timeout.Token);
        var firstViewEnvelope = await first.B.ReceiveAsync(timeout.Token);
        Assert.NotNull(firstViewEnvelope);
        Assert.Equal(MessageTypes.StateView, firstViewEnvelope!.Type);
        Assert.Equal(1, firstViewEnvelope.Read<GameView>()!.ViewerPlayerId);

        await session.ReconnectAsync(1, second.A, timeout.Token);
        var reconnectView = await second.B.ReceiveAsync(timeout.Token);
        Assert.NotNull(reconnectView);
        Assert.Equal(MessageTypes.StateView, reconnectView!.Type);
        Assert.Equal(1, reconnectView.Read<GameView>()!.ViewerPlayerId);

        await session.BroadcastViewsAsync(timeout.Token);
        var nextView = await second.B.ReceiveAsync(timeout.Token);
        Assert.NotNull(nextView);
        Assert.Equal(MessageTypes.StateView, nextView!.Type);
        Assert.Null(await first.B.ReceiveAsync(timeout.Token)); // old connection no longer receives broadcasts
    }

    private static PlayerDecision AutoDecide(DecisionRequest request)
    {
        switch (request)
        {
            case PlayPhaseRequest play:
            {
                var option = play.Options.FirstOrDefault(candidate => candidate.Kind != PlayOptionKind.EndPhase)
                    ?? play.Options.First(candidate => candidate.Kind == PlayOptionKind.EndPhase);
                return PlayerDecision.Option(option.Id);
            }

            case ChooseCardsRequest choose:
                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());

            case ChooseOptionRequest option:
                if (option.Options.Count == 0)
                {
                    return PlayerDecision.Cancel();
                }

                var chosen = option.Options.FirstOrDefault(candidate => candidate.Id == "yes") ?? option.Options[0];
                return PlayerDecision.Option(chosen.Id);

            case ChooseTargetCardRequest target:
                return PlayerDecision.Option(target.Options[0].Id);

            default:
                throw new InvalidOperationException($"Unsupported request {request.GetType().Name}.");
        }
    }

    private sealed class AutoAgent : IPlayerAgent
    {
        public ValueTask<PlayerDecision> DecideAsync(
            DecisionRequest request,
            CancellationToken cancellationToken = default) => ValueTask.FromResult(AutoDecide(request));
    }
}
