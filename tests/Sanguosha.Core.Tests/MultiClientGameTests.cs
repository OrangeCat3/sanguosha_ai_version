using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Net;

namespace Sanguosha.Core.Tests;

public class MultiClientGameTests
{
    [Fact]
    public async Task Hosted_game_with_two_remote_tcp_clients_completes()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        await using var lobby = new NetworkLobby(0);

        var connect1 = RemoteGameClient.ConnectAsync("127.0.0.1", lobby.Port, "远程一", timeout.Token);
        var accepted1 = await lobby.AcceptAsync(timeout.Token);
        await using var client1 = await connect1;
        Assert.Equal(1, client1.PlayerId);

        var connect2 = RemoteGameClient.ConnectAsync("127.0.0.1", lobby.Port, "远程二", timeout.Token);
        var accepted2 = await lobby.AcceptAsync(timeout.Token);
        await using var client2 = await connect2;
        Assert.Equal(2, client2.PlayerId);

        var setup = new GameSetup
        {
            Players =
            [
                new PlayerSetup("主机·孙权", "sunquan"),
                new PlayerSetup("远程一", "caocao"),
                new PlayerSetup("远程二", "diaochan"),
                new PlayerSetup("电脑·刘备", "liubei"),
                new PlayerSetup("电脑·关羽", "guanyu"),
            ],
            Deck = ClassicDeck.CreateMilitaryStruggleDeck(),
            Seed = 20261220,
            FixedIdentities =
            [
                Identity.Rebel, Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Renegade,
            ],
        };
        var hostAgents = new Dictionary<int, IPlayerAgent>
        {
            [0] = new AutoAgent(),
            [3] = new AutoAgent(),
            [4] = new AutoAgent(),
        };
        var connections = new Dictionary<int, INetworkConnection>
        {
            [1] = accepted1.Connection,
            [2] = accepted2.Connection,
        };
        await using var session = new HostedGameSession(setup, hostAgents, connections);

        var views1 = 0;
        var views2 = 0;
        var decisions1 = 0;
        var decisions2 = 0;
        using var loopCts = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        var loop1 = Task.Run(() => client1.RunAsync(
            _ =>
            {
                Interlocked.Increment(ref views1);
                return Task.CompletedTask;
            },
            request =>
            {
                Interlocked.Increment(ref decisions1);
                return Task.FromResult(AutoDecide(request));
            },
            loopCts.Token));
        var loop2 = Task.Run(() => client2.RunAsync(
            _ =>
            {
                Interlocked.Increment(ref views2);
                return Task.CompletedTask;
            },
            request =>
            {
                Interlocked.Increment(ref decisions2);
                return Task.FromResult(AutoDecide(request));
            },
            loopCts.Token));

        await session.RunAsync(timeout.Token);

        Assert.NotEqual(GameWinner.None, session.Engine.State.Winner);
        Assert.True(Volatile.Read(ref views1) > 0);
        Assert.True(Volatile.Read(ref views2) > 0);
        Assert.True(Volatile.Read(ref decisions1) > 0);
        Assert.True(Volatile.Read(ref decisions2) > 0);
        await Task.Delay(100, timeout.Token);

        loopCts.Cancel();
        try
        {
            await Task.WhenAll(loop1, loop2).WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (OperationCanceledException)
        {
            // Expected: both client receive loops are stopped after the game ended.
        }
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
