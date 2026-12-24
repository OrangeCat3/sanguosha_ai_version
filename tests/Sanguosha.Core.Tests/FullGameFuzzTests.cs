using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Tests;

public class FullGameFuzzTests
{
    [Fact]
    public async Task All_generals_play_full_random_games_without_runtime_errors()
    {
        var (failures, incomplete) = await RunSweepAsync(playerCount: 5, games: 3000, seedBase: 9000);
        Assert.True(failures.Count == 0, string.Join("\n\n", failures));
        // A few defensive line-ups (for example 华佗 + 孙尚香 + 陆逊) can genuinely grind past
        // the 150-turn safety cap. They are not runtime failures; only guard against systemic stalls.
        Assert.True(incomplete.Count <= 20, string.Join("\n", incomplete));
    }

    [Fact]
    public async Task Eight_player_games_run_without_runtime_errors()
    {
        var (failures, incomplete) = await RunSweepAsync(playerCount: 8, games: 600, seedBase: 12000);
        Assert.True(failures.Count == 0, string.Join("\n\n", failures));
        Assert.True(incomplete.Count <= 12, string.Join("\n", incomplete));
    }

    private static async Task<(List<string> Failures, List<string> Incomplete)> RunSweepAsync(
        int playerCount,
        int games,
        int seedBase)
    {
        var allGenerals = GeneralCatalog.All.Select(general => general.Id).ToArray();
        var failures = new List<string>();
        var incomplete = new List<string>();
        for (var game = 0; game < games; game++)
        {
            var generalIds = Enumerable.Range(0, playerCount)
                .Select(seat => allGenerals[(game * playerCount + seat) % allGenerals.Length])
                .ToArray();
            var setup = new GameSetup
            {
                Players = generalIds.Select((id, seat) => new PlayerSetup($"P{seat}", id)).ToArray(),
                Deck = ClassicDeck.CreateMilitaryStruggleDeck(),
                Seed = seedBase + game,
            };
            var agents = Enumerable.Range(0, playerCount)
                .Select(seat => (IPlayerAgent)new FuzzAgent(seedBase + 500 + game * 17 + seat))
                .ToArray();
            var engine = new GameEngine(
                setup,
                agents.Select((agent, seat) => new KeyValuePair<int, IPlayerAgent>(seat, agent)).ToDictionary());
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try
            {
                while (engine.State.Winner == GameWinner.None && engine.State.TurnNumber < 150)
                {
                    await engine.PlayTurnAsync(timeout.Token);
                }

                if (engine.State.Winner == GameWinner.None)
                {
                    incomplete.Add($"game {game}: {string.Join(",", generalIds)} ended with turn limit {engine.State.TurnNumber}");
                }
            }
            catch (Exception exception)
            {
                failures.Add($"game {game} ({string.Join(",", generalIds)}): {exception}");
            }
        }

        return (failures, incomplete);
    }

    private sealed class FuzzAgent : IPlayerAgent
    {
        private readonly GameRandom _random;

        public FuzzAgent(int seed)
        {
            _random = new GameRandom(seed);
        }

        public ValueTask<PlayerDecision> DecideAsync(
            DecisionRequest request,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (request)
            {
                case PlayPhaseRequest play:
                {
                    var nonEnd = play.Options.Where(option => option.Kind != PlayOptionKind.EndPhase).ToArray();
                    if (nonEnd.Length > 0 && _random.NextInt(100) < 80)
                    {
                        return ValueTask.FromResult(
                            PlayerDecision.Option(nonEnd[_random.NextInt(nonEnd.Length)].Id));
                    }

                    return ValueTask.FromResult(
                        PlayerDecision.Option(play.Options.First(option => option.Kind == PlayOptionKind.EndPhase).Id));
                }

                case ChooseCardsRequest choose:
                {
                    if (choose.AllowCancel && choose.MinCount == 0)
                    {
                        return ValueTask.FromResult(PlayerDecision.Cancel());
                    }

                    var candidates = choose.CandidateCardIds.ToArray();
                    var picked = new int[choose.MinCount];
                    for (var i = 0; i < picked.Length; i++)
                    {
                        var index = _random.NextInt(candidates.Length - i);
                        picked[i] = candidates[index];
                        candidates[index] = candidates[candidates.Length - 1 - i];
                    }

                    return ValueTask.FromResult(PlayerDecision.Cards(picked));
                }

                case ChooseOptionRequest option:
                {
                    if (option.Options.Count == 0)
                    {
                        return ValueTask.FromResult(PlayerDecision.Cancel());
                    }

                    if (option.AllowCancel && _random.NextInt(100) < 15)
                    {
                        return ValueTask.FromResult(PlayerDecision.Cancel());
                    }

                    return ValueTask.FromResult(
                        PlayerDecision.Option(option.Options[_random.NextInt(option.Options.Count)].Id));
                }

                case ChooseTargetCardRequest target:
                {
                    if (target.Options.Count == 0)
                    {
                        throw new InvalidOperationException("Target-card request has no options.");
                    }

                    return ValueTask.FromResult(
                        PlayerDecision.Option(target.Options[_random.NextInt(target.Options.Count)].Id));
                }

                default:
                    throw new InvalidOperationException($"Unexpected request {request.GetType().Name}.");
            }
        }
    }
}
