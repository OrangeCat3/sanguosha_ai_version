using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Net;

namespace Sanguosha.Core.Tests;

public class NetworkSessionTests
{
    [Fact]
    public async Task Lobby_assigns_a_seat_and_remote_client_receives_welcome()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var lobby = new NetworkLobby(0);

        var connectTask = RemoteGameClient.ConnectAsync("127.0.0.1", lobby.Port, "远程小明", timeout.Token);
        var accepted = await lobby.AcceptAsync(timeout.Token);
        await using var client = await connectTask;

        Assert.Equal(1, accepted.PlayerId);
        Assert.Equal("远程小明", accepted.Name);
        Assert.Equal(accepted.PlayerId, client.PlayerId);
        Assert.Equal("远程小明", client.Name);
        Assert.Single(lobby.Clients);
    }

    [Fact]
    public async Task Hosted_session_sends_filtered_views_and_uses_the_remote_players_decisions()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        await using var lobby = new NetworkLobby(0);
        var connectTask = RemoteGameClient.ConnectAsync("127.0.0.1", lobby.Port, "远程小明", timeout.Token);
        var accepted = await lobby.AcceptAsync(timeout.Token);
        await using var client = await connectTask;
        Assert.Equal(1, client.PlayerId);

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
            Deck = Sanguosha.Core.Cards.ClassicDeck.CreateMilitaryStruggleDeck(),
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
        var connections = new Dictionary<int, INetworkConnection>
        {
            [accepted.PlayerId] = accepted.Connection,
        };
        await using var session = new HostedGameSession(setup, hostAgents, connections);
        Assert.Equal(1, session.Engine.State.CurrentPlayerId); // remote seat is the lord and starts

        var views = new List<GameView>();
        var decisionCount = 0;
        var loopTask = Task.Run(() => client.RunAsync(
            view =>
            {
                lock (views)
                {
                    views.Add(view);
                }

                return Task.CompletedTask;
            },
            request =>
            {
                Interlocked.Increment(ref decisionCount);
                return Task.FromResult(AutoDecide(request));
            },
            timeout.Token));

        await session.Engine.PlayTurnAsync(timeout.Token);
        Assert.Equal(1, session.Engine.State.TurnNumber);
        await session.BroadcastViewsAsync(timeout.Token);

        GameView? last = null;
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            lock (views)
            {
                last = views.Count > 0 ? views[^1] : null;
            }

            if (last is not null &&
                last.TurnNumber == 1 &&
                (last.CurrentPlayerId == 2 || last.Winner != (int)GameWinner.None))
            {
                break;
            }

            await Task.Delay(15, timeout.Token);
        }

        Assert.NotNull(last);
        Assert.Equal(1, last!.ViewerPlayerId);
        Assert.Equal(1, last.TurnNumber);
        Assert.True(last.CurrentPlayerId == 2 || last.Winner != (int)GameWinner.None);
        Assert.True(Volatile.Read(ref decisionCount) >= 1);

        List<GameView> viewsSnapshot;
        lock (views)
        {
            viewsSnapshot = views.ToList();
        }

        Assert.Contains(viewsSnapshot, view => view.ViewerPlayerId == 1 && view.Hand.Count > 0);
        var expected = GameViewBuilder.Create(session.Engine.State, 1);
        Assert.Equal(expected.Hand.Select(card => card.CardId), last.Hand.Select(card => card.CardId));
        Assert.Equal(expected.Players.Count, last.Players.Count);
        Assert.Null(last.Players[0].Identity); // 主机是反贼，身份未公开
        Assert.Equal("Lord", last.Players[1].Identity);

        await session.DisposeAsync();
        await loopTask.WaitAsync(TimeSpan.FromSeconds(5));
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
