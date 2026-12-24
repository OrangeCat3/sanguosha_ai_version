using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class LuckCardTests
{
    private const string LuckPromptMarker = "手气卡";

    private static RespondAgent CreateAgent(int playerId, Func<int, int, PlayerDecision> luckResponder)
    {
        RespondAgent? agent = null;
        agent = new RespondAgent(request =>
        {
            if (request is ChooseOptionRequest option && option.Prompt.Contains(LuckPromptMarker))
            {
                // Requests.Add runs before this callback, so the current prompt is already counted.
                var previousLuckPrompts = agent!.Requests.Count(candidate =>
                    candidate is ChooseOptionRequest luck && luck.Prompt.Contains(LuckPromptMarker)) - 1;
                return luckResponder(playerId, previousLuckPrompts);
            }

            return DefaultDecision(request);
        });
        return agent;
    }

    private static PlayerDecision DefaultDecision(DecisionRequest request) => request switch
    {
        ChooseCardsRequest choose => PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray()),
        PlayPhaseRequest play => PlayerDecision.Option(
            play.Options.First(candidate => candidate.Kind == PlayOptionKind.EndPhase).Id),
        ChooseOptionRequest option => option.AllowCancel
            ? PlayerDecision.Cancel()
            : PlayerDecision.Option(option.Options[0].Id),
        _ => throw new InvalidOperationException($"Unexpected request {request.GetType().Name}."),
    };

    private static GameFixture NewGame(int luckCardCount, Func<int, int, PlayerDecision> luckResponder)
    {
        var agents = new IPlayerAgent[]
        {
            CreateAgent(0, luckResponder),
            CreateAgent(1, luckResponder),
        };
        var setup = new GameSetup
        {
            Players =
            [
                new PlayerSetup("P0", "sunquan"),
                new PlayerSetup("P1", "caocao"),
            ],
            Deck = TestDecks.Basic(30),
            Seed = 2026,
            InitialHandSize = 4,
            ShuffleDeck = true,
            FixedIdentities = [Identity.Lord, Identity.Rebel],
            LuckCardCount = luckCardCount,
        };
        var agentMap = new Dictionary<int, IPlayerAgent> { [0] = agents[0], [1] = agents[1] };
        return new GameFixture(new GameEngine(setup, agentMap), agents);
    }

    private static List<ChooseOptionRequest> LuckRequests(IPlayerAgent agent, int playerId) =>
        Assert.IsType<RespondAgent>(agent).Requests
            .OfType<ChooseOptionRequest>()
            .Where(request => request.PlayerId == playerId && request.Prompt.Contains(LuckPromptMarker))
            .ToList();

    private static List<int> AllZoneCards(GameState state) =>
        state.Players.SelectMany(player => player.Hand)
            .Concat(state.DrawPile)
            .Concat(state.DiscardPile)
            .Concat(state.ProcessingArea)
            .ToList();

    [Fact]
    public async Task Default_setup_does_not_prompt_luck_cards()
    {
        var agents = new IPlayerAgent[] { new PickFirstAgent(), new PickFirstAgent() };
        var setup = new GameSetup
        {
            Players =
            [
                new PlayerSetup("P0", "sunquan"),
                new PlayerSetup("P1", "caocao"),
            ],
            Deck = TestDecks.Basic(30),
            Seed = 2026,
            InitialHandSize = 4,
            FixedIdentities = [Identity.Lord, Identity.Rebel],
        };
        var engine = new GameEngine(
            setup,
            new Dictionary<int, IPlayerAgent> { [0] = agents[0], [1] = agents[1] });

        Assert.Equal(0, setup.LuckCardCount);
        var otherHandBefore = engine.State.Player(1).Hand.ToArray();

        await engine.RunOpeningLuckCardsAsync();
        await engine.PlayTurnAsync();

        var requests = agents.Cast<PickFirstAgent>().SelectMany(agent => agent.Requests).ToList();
        Assert.DoesNotContain(requests, request => request.Prompt.Contains(LuckPromptMarker));
        Assert.DoesNotContain(engine.State.Log, line => line.Contains("uses a luck card"));
        Assert.Equal(1, engine.State.TurnNumber);
        Assert.Equal(otherHandBefore, engine.State.Player(1).Hand);
        Assert.Equal(30, AllZoneCards(engine.State).Distinct().Count());
    }

    [Fact]
    public async Task Player_can_use_up_to_three_luck_cards_and_keep_four_cards()
    {
        var fixture = NewGame(3, (_, _) => PlayerDecision.Option("use_luck"));
        var engine = fixture.Engine;
        var state = engine.State;

        await engine.RunOpeningLuckCardsAsync();

        foreach (var player in state.Players)
        {
            var requests = LuckRequests(fixture.Agents[player.Id], player.Id);
            Assert.Equal(3, requests.Count);
            Assert.Equal(4, player.Hand.Count);

            for (var index = 0; index < requests.Count; index++)
            {
                var request = requests[index];
                Assert.Equal(player.Id, request.PlayerId);
                Assert.Equal($"开局手气卡：剩余 {3 - index}/3 张，是否更换起始手牌？", request.Prompt);
                Assert.True(request.AllowCancel);
                Assert.Equal(["use_luck", "keep_hand"], request.Options.Select(option => option.Id).ToArray());
            }

            Assert.Equal(3, state.Log.Count(line => line.Contains($"Player {player.Id} uses a luck card")));
        }

        Assert.Contains(state.Log, line => line.Contains("uses a luck card"));
        var allCards = AllZoneCards(state);
        Assert.Equal(30, allCards.Count);
        Assert.Equal(30, allCards.Distinct().Count());
        Assert.Equal(state.Cards.Keys.OrderBy(id => id), allCards.OrderBy(id => id));
        Assert.Equal(22, state.DrawPile.Count);
        Assert.Empty(state.DiscardPile);
        Assert.Empty(state.ProcessingArea);

        // Running the opening step again must not prompt anyone a fourth time.
        await engine.RunOpeningLuckCardsAsync();
        Assert.Equal(3, LuckRequests(fixture.Agents[0], 0).Count);
        Assert.Equal(3, LuckRequests(fixture.Agents[1], 1).Count);
    }

    [Fact]
    public async Task Player_choosing_keep_hand_stops_further_luck_card_prompts()
    {
        var fixture = NewGame(3, (playerId, previousPrompts) =>
            playerId == 0 && previousPrompts == 0
                ? PlayerDecision.Option("use_luck")
                : PlayerDecision.Option("keep_hand"));
        var engine = fixture.Engine;

        await engine.RunOpeningLuckCardsAsync();

        // Player 0 used once and kept on the second prompt; player 1 kept immediately.
        Assert.Equal(2, LuckRequests(fixture.Agents[0], 0).Count);
        Assert.Single(LuckRequests(fixture.Agents[1], 1));
        Assert.Single(engine.State.Log, line => line.Contains("Player 0 uses a luck card"));
        Assert.DoesNotContain(engine.State.Log, line => line.Contains("Player 1 uses a luck card"));
        Assert.All(engine.State.Players, player => Assert.Equal(4, player.Hand.Count));
        var allCards = AllZoneCards(engine.State);
        Assert.Equal(30, allCards.Distinct().Count());
    }

    [Fact]
    public async Task Play_turn_triggers_luck_cards_once_when_not_run_explicitly()
    {
        var fixture = NewGame(3, (playerId, _) =>
            playerId == 0
                ? PlayerDecision.Option("use_luck")
                : PlayerDecision.Option("keep_hand"));
        var engine = fixture.Engine;

        await engine.PlayTurnAsync();
        Assert.Equal(3, LuckRequests(fixture.Agents[0], 0).Count);
        Assert.Single(LuckRequests(fixture.Agents[1], 1));

        var requestedBefore = engine.State.Players.Sum(player => LuckRequests(fixture.Agents[player.Id], player.Id).Count);
        for (var i = 0; i < 3 && engine.State.Winner == GameWinner.None; i++)
        {
            await engine.PlayTurnAsync();
        }

        var requestedAfter = engine.State.Players.Sum(player => LuckRequests(fixture.Agents[player.Id], player.Id).Count);
        Assert.Equal(requestedBefore, requestedAfter);
    }

    [Fact]
    public async Task Invalid_luck_card_option_is_rejected()
    {
        var fixture = NewGame(3, (_, _) => PlayerDecision.Option("bogus"));
        var engine = fixture.Engine;

        var error = await Assert.ThrowsAsync<InvalidDecisionException>(
            () => engine.RunOpeningLuckCardsAsync());
        Assert.Equal(0, error.PlayerId);
        Assert.Contains("Invalid luck card option 'bogus'", error.Message);
    }
}
