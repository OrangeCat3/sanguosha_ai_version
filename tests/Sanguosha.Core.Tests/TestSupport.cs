using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

internal sealed class PickFirstAgent : IPlayerAgent
{
    public List<DecisionRequest> Requests { get; } = [];

    public ValueTask<PlayerDecision> DecideAsync(DecisionRequest request, CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        return request switch
        {
            ChooseCardsRequest choose => ValueTask.FromResult(
                PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray())),
            PlayPhaseRequest play => ValueTask.FromResult(
                PlayerDecision.Option(play.Options.First(option => option.Kind == PlayOptionKind.EndPhase).Id)),
            ChooseOptionRequest option => ValueTask.FromResult(
                option.AllowCancel ? PlayerDecision.Cancel() : PlayerDecision.Option(option.Options[0].Id)),
            _ => throw new InvalidOperationException($"Unexpected request {request.GetType().Name}."),
        };
    }
}

internal sealed class RespondAgent(Func<DecisionRequest, PlayerDecision> responder) : IPlayerAgent
{
    public List<DecisionRequest> Requests { get; } = [];

    public ValueTask<PlayerDecision> DecideAsync(DecisionRequest request, CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        return ValueTask.FromResult(responder(request));
    }
}

internal static class TestDecks
{
    private static readonly string[] Definitions = ["sha", "shan", "tao"];
    private static readonly Suit[] Suits = [Suit.Spade, Suit.Heart, Suit.Club, Suit.Diamond];

    public static List<CardInstance> Basic(int count) =>
        Enumerable.Range(1, count)
            .Select(i => new CardInstance(
                Id: i,
                DefinitionId: Definitions[(i - 1) % Definitions.Length],
                Suit: Suits[(i - 1) % Suits.Length],
                Rank: ((i - 1) % 13) + 1))
            .ToList();

    /// <summary>Builds physical cards 1..N from explicit definition ids (suit/rank cycle deterministically).</summary>
    public static List<CardInstance> FromDefinitions(params string[] definitionIds) =>
        definitionIds.Select((definitionId, index) => new CardInstance(
                Id: index + 1,
                DefinitionId: definitionId,
                Suit: Suits[index % Suits.Length],
                Rank: (index % 13) + 1))
            .ToList();
}

internal sealed record GameFixture(GameEngine Engine, IPlayerAgent[] Agents);

internal static class TestGames
{
    private static readonly string[] GeneralIds =
    [
        "sunquan", "liubei", "caocao", "guanyu", "diaochan", "lvbu", "zhouyu", "zhaoyun",
    ];

    public static GameFixture NewGame(
        int players = 5,
        int deckSize = 100,
        int seed = 42,
        int initialHandSize = 4,
        IReadOnlyList<Identity>? identities = null,
        Func<int, IPlayerAgent>? agentFactory = null,
        IReadOnlyList<CardInstance>? deck = null,
        bool shuffleDeck = true,
        IReadOnlyList<string>? generalIds = null)
    {
        var agents = Enumerable.Range(0, players)
            .Select(i => agentFactory?.Invoke(i) ?? new PickFirstAgent())
            .ToArray();
        var agentMap = agents
            .Select((agent, i) => new KeyValuePair<int, IPlayerAgent>(i, agent))
            .ToDictionary();
        var ids = generalIds ?? GeneralIds;
        var setups = Enumerable.Range(0, players)
            .Select(i => new PlayerSetup($"P{i}", ids[i % ids.Count]))
            .ToArray();

        var setup = new GameSetup
        {
            Players = setups,
            Deck = deck ?? TestDecks.Basic(deckSize),
            Seed = seed,
            InitialHandSize = initialHandSize,
            FixedIdentities = identities,
            ShuffleDeck = shuffleDeck,
        };

        return new GameFixture(new GameEngine(setup, agentMap), agents);
    }
}
