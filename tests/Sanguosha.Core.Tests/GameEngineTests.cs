using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class GameEngineTests
{
    private static readonly Identity[] FivePlayerIdentities =
    [
        Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Rebel, Identity.Renegade,
    ];

    [Fact]
    public void New_game_deals_four_cards_and_conserves_deck()
    {
        var fixture = TestGames.NewGame(deckSize: 100, identities: FivePlayerIdentities);
        var state = fixture.Engine.State;

        Assert.Equal(5, state.Players.Count);
        Assert.All(state.Players, p => Assert.Equal(4, p.Hand.Count));
        Assert.Equal(80, state.DrawPile.Count);
        Assert.Empty(state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
        Assert.Equal(100, state.Cards.Count);

        var allZoneCards = state.Players.SelectMany(p => p.Hand)
            .Concat(state.DrawPile)
            .Concat(state.DiscardPile)
            .Concat(state.ProcessingArea)
            .ToList();
        Assert.Equal(100, allZoneCards.Count);
        Assert.Equal(100, allZoneCards.Distinct().Count());
        Assert.Equal(state.Cards.Keys.OrderBy(x => x), allZoneCards.OrderBy(x => x));

        Assert.Same(state.Lord, state.CurrentPlayer);
        Assert.Equal(0, state.CurrentPlayerId);
        Assert.True(state.Lord.IdentityRevealed);
        Assert.All(state.Players.Where(p => p.Identity != Identity.Lord), p => Assert.False(p.IdentityRevealed));
        Assert.Equal(0, state.TurnNumber);
        Assert.Equal(GameWinner.None, state.Winner);
    }

    [Fact]
    public void Lord_receives_extra_max_hp_in_five_player_game()
    {
        var fixture = TestGames.NewGame(deckSize: 60, identities: FivePlayerIdentities);
        var state = fixture.Engine.State;

        // P0 uses 孙权 (base 4 HP), P1 uses 刘备 (base 4 HP).
        Assert.Equal(5, state.Player(0).MaxHp);
        Assert.Equal(5, state.Player(0).Hp);
        Assert.Equal(4, state.Player(1).MaxHp);
        Assert.Equal(4, state.Player(1).Hp);
        Assert.Equal("sunquan", state.Player(0).GeneralId);
        Assert.Equal("刘备", Sanguosha.Core.Generals.GeneralCatalog.Get(state.Player(1).GeneralId).Name);
    }

    [Fact]
    public void Small_private_test_game_does_not_apply_lord_hp_bonus()
    {
        var fixture = TestGames.NewGame(
            players: 2,
            deckSize: 20,
            identities: [Identity.Lord, Identity.Rebel]);

        Assert.Equal(4, fixture.Engine.State.Player(0).MaxHp);
    }

    [Fact]
    public async Task Play_turn_draws_two_and_discards_down_to_hp()
    {
        var fixture = TestGames.NewGame(deckSize: 100, identities: FivePlayerIdentities);
        var engine = fixture.Engine;
        var state = engine.State;
        var lord = state.Player(0);
        var agent = Assert.IsType<PickFirstAgent>(fixture.Agents[0]);

        var handBefore = lord.Hand.ToArray();
        var drawPileBefore = state.DrawPile.ToArray();
        var discardBefore = state.DiscardPile.Count;

        await engine.PlayTurnAsync();

        // Lord has 5 HP: 4 + 2 drawn = 6, discards 1, ends with 5.
        Assert.Equal(5, lord.Hand.Count);
        Assert.Contains(agent.Requests, item => item is PlayPhaseRequest);
        var request = Assert.Single(agent.Requests.OfType<ChooseCardsRequest>());
        Assert.Equal(0, request.PlayerId);
        Assert.Equal(1, request.MinCount);
        Assert.Equal(1, request.MaxCount);
        Assert.False(request.AllowCancel);
        Assert.Contains("弃牌阶段", request.Prompt);
        Assert.Equal(6, request.CandidateCardIds.Count);
        Assert.Equal(handBefore.Concat(drawPileBefore.Take(2)).OrderBy(x => x), request.CandidateCardIds.OrderBy(x => x));

        Assert.Equal(discardBefore + 1, state.DiscardPile.Count);
        Assert.Equal(request.CandidateCardIds[0], state.DiscardPile[^1]);
        Assert.Equal(78, state.DrawPile.Count);
        Assert.Equal(1, state.TurnNumber);
        Assert.Equal(GamePhase.None, state.Phase);
        Assert.Equal(1, state.CurrentPlayerId);
        Assert.Equal(drawPileBefore.Skip(2), state.DrawPile);
        Assert.Equal(100, TotalCards(state));
    }

    [Fact]
    public async Task Second_turn_runs_for_next_seat_and_requests_more_discards()
    {
        var fixture = TestGames.NewGame(deckSize: 100, identities: FivePlayerIdentities);
        var engine = fixture.Engine;
        var state = engine.State;

        await engine.PlayTurnAsync();
        await engine.PlayTurnAsync();

        // P1 has 4 HP: 4 + 2 - 2 = 4.
        Assert.Equal(4, state.Player(1).Hand.Count);
        var secondAgent = Assert.IsType<PickFirstAgent>(fixture.Agents[1]);
        var request = Assert.Single(secondAgent.Requests.OfType<ChooseCardsRequest>());
        Assert.Equal(1, request.PlayerId);
        Assert.Equal(2, request.MinCount);
        Assert.Equal(2, request.MaxCount);
        Assert.Equal(4, state.Player(1).Hand.Count);
        Assert.Equal(2, state.TurnNumber);
        Assert.Equal(2, state.CurrentPlayerId);
    }

    [Fact]
    public async Task Turn_order_skips_dead_players()
    {
        var fixture = TestGames.NewGame(deckSize: 100, identities: FivePlayerIdentities);
        var engine = fixture.Engine;
        var state = engine.State;
        state.Player(1).Alive = false;

        await engine.PlayTurnAsync();

        Assert.Equal(2, state.CurrentPlayerId);
        Assert.Equal(2, engine.ActingPlayer.Id);
        await engine.PlayTurnAsync();
        Assert.Equal(2, state.TurnNumber);
        Assert.Equal(3, state.CurrentPlayerId);
    }

    [Fact]
    public async Task Draw_pile_refills_from_discard_when_empty()
    {
        var fixture = TestGames.NewGame(deckSize: 22, identities: FivePlayerIdentities);
        var engine = fixture.Engine;
        var state = engine.State;

        // 20 cards dealt -> 2 left in draw pile. Move them to discard to force a refill.
        state.DiscardPile.AddRange(state.DrawPile);
        state.DrawPile.Clear();

        await engine.PlayTurnAsync();

        Assert.Contains(state.Log, line => line.Contains("shuffled into a new draw pile", StringComparison.Ordinal));
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Single(state.DiscardPile);
        Assert.Empty(state.DrawPile);
        Assert.Equal(22, TotalCards(state));
        Assert.Equal(1, state.TurnNumber);
    }

    [Fact]
    public async Task Empty_draw_and_discard_piles_raise_rule_error()
    {
        var fixture = TestGames.NewGame(deckSize: 20, identities: FivePlayerIdentities);
        await Assert.ThrowsAsync<GameRuleException>(() => fixture.Engine.PlayTurnAsync());
        Assert.Equal(GamePhase.None, fixture.Engine.State.Phase);
    }

    [Fact]
    public async Task Invalid_discard_choices_are_rejected()
    {
        var fixture = TestGames.NewGame(
            deckSize: 60,
            identities: FivePlayerIdentities,
            agentFactory: i => i == 0
                ? new RespondAgent(request =>
                    request switch
                    {
                        PlayPhaseRequest play => PlayerDecision.Option(
                            play.Options.First(option => option.Kind == PlayOptionKind.EndPhase).Id),
                        ChooseCardsRequest choose => PlayerDecision.Cards(
                            choose.CandidateCardIds.Take(choose.MinCount + 1).ToArray()),
                        _ => throw new InvalidOperationException(),
                    })
                : new PickFirstAgent());

        var error = await Assert.ThrowsAsync<InvalidDecisionException>(() => fixture.Engine.PlayTurnAsync());
        Assert.Equal(0, error.PlayerId);
        Assert.Contains("Expected", error.Message);
    }

    [Fact]
    public async Task Card_outside_candidates_is_rejected()
    {
        var fixture = TestGames.NewGame(
            deckSize: 60,
            identities: FivePlayerIdentities,
            agentFactory: i => i == 0
                ? new RespondAgent(request => request is PlayPhaseRequest play
                    ? PlayerDecision.Option(play.Options.First(option => option.Kind == PlayOptionKind.EndPhase).Id)
                    : PlayerDecision.Cards(999))
                : new PickFirstAgent());

        var error = await Assert.ThrowsAsync<InvalidDecisionException>(() => fixture.Engine.PlayTurnAsync());
        Assert.Equal(0, error.PlayerId);
        Assert.Contains("valid candidate", error.Message);
    }

    [Fact]
    public void Duplicate_card_ids_are_rejected()
    {
        var deck = TestDecks.Basic(20);
        deck[1] = deck[1] with { Id = deck[0].Id };
        var setup = new GameSetup
        {
            Players = Enumerable.Range(0, 5).Select(i => new PlayerSetup($"P{i}", "sunquan")).ToArray(),
            Deck = deck,
            FixedIdentities = FivePlayerIdentities,
        };
        var agents = Enumerable.Range(0, 5)
            .Select(i => new KeyValuePair<int, IPlayerAgent>(i, new PickFirstAgent()))
            .ToDictionary();

        Assert.Throws<ArgumentException>(() => new GameEngine(setup, agents));
    }

    private static int TotalCards(GameState state) =>
        state.Players.Sum(p => p.Hand.Count + p.Equipment.Count + p.JudgmentArea.Count)
        + state.DrawPile.Count
        + state.DiscardPile.Count
        + state.ProcessingArea.Count;
}
