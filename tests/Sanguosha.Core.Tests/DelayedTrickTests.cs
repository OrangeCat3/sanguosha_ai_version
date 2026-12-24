using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class DelayedTrickTests
{
    private static readonly Identity[] Identities =
    [
        Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Rebel, Identity.Renegade,
    ];

    private static List<string> TopWithP0(params string[] p0Hand)
    {
        var list = p0Hand.ToList();
        while (list.Count < 20)
        {
            list.Add("tao");
        }

        list.Add("shan");
        list.Add("shan");
        return list;
    }

    private static GameFixture NewScenario(
        IReadOnlyList<string> topCards,
        Func<int, IPlayerAgent>? agentFactory = null)
    {
        var definitions = topCards.Concat(Enumerable.Repeat("shan", 40)).ToArray();
        var deck = TestDecks.FromDefinitions(definitions);
        return TestGames.NewGame(
            players: 5,
            deck: deck,
            identities: Identities,
            shuffleDeck: false,
            agentFactory: agentFactory);
    }

    private static RespondAgent PlayCardsThenEnd(params (int CardId, int TargetId)[] plan)
    {
        var index = 0;
        return new RespondAgent(request =>
        {
            if (request is not PlayPhaseRequest play)
            {
                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
            }

            if (index < plan.Length)
            {
                var (cardId, targetId) = plan[index];
                var option = play.Options.Single(candidate =>
                    candidate.Kind == PlayOptionKind.UseCard &&
                    candidate.CardId == cardId &&
                    (targetId < 0
                        ? candidate.TargetIds.Count == 0
                        : candidate.TargetIds.SequenceEqual(new[] { targetId })));
                index++;
                return PlayerDecision.Option(option.Id);
            }

            return PlayerDecision.Option(
                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
        });
    }

    private static void PutOnTop(GameState state, int cardId)
    {
        Assert.True(state.DrawPile.Remove(cardId));
        state.DrawPile.Insert(0, cardId);
    }

    [Fact]
    public async Task Lebu_skips_play_phase_when_judgment_is_not_heart()
    {
        var fixture = NewScenario(TopWithP0("lebu", "shan", "shan", "shan"),
            i => i == 0 ? PlayCardsThenEnd((1, 1)) : new PickFirstAgent());
        var engine = fixture.Engine;
        var state = engine.State;

        await engine.PlayTurnAsync();
        await engine.PlayTurnAsync();

        Assert.Equal(2, state.TurnNumber);
        Assert.Equal(2, state.CurrentPlayerId);
        Assert.Contains(1, state.DiscardPile); // 乐不思蜀 itself
        Assert.Contains(23, state.DiscardPile); // the club judgment card (not a heart)
        Assert.Empty(state.Player(1).JudgmentArea);
        Assert.False(state.Player(1).SkipPlayPhase);

        var agent1 = Assert.IsType<PickFirstAgent>(fixture.Agents[1]);
        Assert.Empty(agent1.Requests.OfType<PlayPhaseRequest>());
        var discard = Assert.Single(agent1.Requests.OfType<ChooseCardsRequest>());
        Assert.Equal(2, discard.MinCount); // 4 original + 2 drawn - 4 HP
        Assert.Equal(4, state.Player(1).Hand.Count);
    }

    [Fact]
    public async Task Lebu_does_not_skip_play_phase_when_judgment_is_heart()
    {
        var fixture = NewScenario(TopWithP0("lebu", "shan", "shan", "shan"),
            i => i == 0 ? PlayCardsThenEnd((1, 1)) : new PickFirstAgent());
        var engine = fixture.Engine;
        var state = engine.State;
        await engine.PlayTurnAsync();

        var heartCard = state.DrawPile.First(cardId => state.Card(cardId).Suit == Suit.Heart);
        PutOnTop(state, heartCard);
        await engine.PlayTurnAsync();

        Assert.Equal(2, state.TurnNumber);
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(heartCard, state.DiscardPile);
        Assert.Empty(state.Player(1).JudgmentArea);
        var agent1 = Assert.IsType<PickFirstAgent>(fixture.Agents[1]);
        Assert.Single(agent1.Requests.OfType<PlayPhaseRequest>());
        Assert.Equal(2, Assert.Single(agent1.Requests.OfType<ChooseCardsRequest>()).MinCount);
    }

    [Fact]
    public async Task Bingliang_skips_draw_phase_when_judgment_is_not_club()
    {
        var fixture = NewScenario(TopWithP0("bingliang", "shan", "shan", "shan"),
            i => i == 0 ? PlayCardsThenEnd((1, 1)) : new PickFirstAgent());
        var engine = fixture.Engine;
        var state = engine.State;
        await engine.PlayTurnAsync();

        var nonClub = state.DrawPile.First(cardId => state.Card(cardId).Suit != Suit.Club);
        PutOnTop(state, nonClub);
        await engine.PlayTurnAsync();

        Assert.Equal(2, state.TurnNumber);
        Assert.Equal(4, state.Player(1).Hand.Count);
        Assert.Equal(39, state.DrawPile.Count); // 40 after P0 turn - 1 judgment; no draw
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(nonClub, state.DiscardPile);
        Assert.Empty(state.Player(1).JudgmentArea);
        Assert.False(state.Player(1).SkipDrawPhase);
        var agent1 = Assert.IsType<PickFirstAgent>(fixture.Agents[1]);
        Assert.Single(agent1.Requests.OfType<PlayPhaseRequest>());
        Assert.Empty(agent1.Requests.OfType<ChooseCardsRequest>());
    }

    [Fact]
    public async Task Delayed_tricks_are_judged_last_placed_first()
    {
        var fixture = NewScenario(TopWithP0("lebu", "bingliang", "shan", "shan"),
            i => i == 0 ? PlayCardsThenEnd((1, 1), (2, 1)) : new PickFirstAgent());
        var engine = fixture.Engine;
        var state = engine.State;

        await engine.PlayTurnAsync();
        Assert.Equal(2, state.Player(1).JudgmentArea.Count);
        Assert.Equal(new[] { 1, 2 }, state.Player(1).JudgmentArea.ToArray());

        // 兵粮寸断 is judged first: club passes, so draw phase is not skipped.
        // 乐不思蜀 is judged second: heart passes, so play phase is not skipped.
        var clubCard = state.DrawPile.First(cardId => state.Card(cardId).Suit == Suit.Club);
        PutOnTop(state, clubCard);
        var heartCard = state.DrawPile.First(cardId => state.Card(cardId).Suit == Suit.Heart);
        state.DrawPile.Remove(heartCard);
        state.DrawPile.Insert(1, heartCard);

        await engine.PlayTurnAsync();

        Assert.Equal(2, state.TurnNumber);
        Assert.Empty(state.Player(1).JudgmentArea);
        Assert.Equal(4, state.Player(1).Hand.Count);
        Assert.Equal(36, state.DrawPile.Count); // 40 - 2 judgments - 2 draws
        var agent1 = Assert.IsType<PickFirstAgent>(fixture.Agents[1]);
        Assert.Single(agent1.Requests.OfType<PlayPhaseRequest>());
        Assert.Single(agent1.Requests.OfType<ChooseCardsRequest>());

        var log = state.Log;
        var bingliangIndex = log.FindIndex(line => line.Contains("judges [兵粮寸断]"));
        var lebuIndex = log.FindIndex(line => line.Contains("judges [乐不思蜀]"));
        Assert.True(bingliangIndex >= 0);
        Assert.True(lebuIndex >= 0);
        Assert.True(bingliangIndex < lebuIndex);
    }

    [Fact]
    public async Task Lightning_deals_three_thunder_damage_on_spade_two_to_nine()
    {
        var fixture = NewScenario(TopWithP0("shandian", "shan", "shan", "shan"));
        var engine = fixture.Engine;
        var state = engine.State;
        Assert.True(state.Player(0).Hand.Remove(1));
        state.Player(0).JudgmentArea.Add(1);
        var hitCard = state.DrawPile.First(cardId =>
            state.Card(cardId).Suit == Suit.Spade && state.Card(cardId).Rank is >= 2 and <= 9);
        PutOnTop(state, hitCard);

        await engine.PlayTurnAsync();

        Assert.Equal(2, state.Player(0).Hp); // 5 - 3 thunder
        Assert.True(state.Player(0).Alive);
        Assert.Empty(state.Player(0).JudgmentArea);
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(hitCard, state.DiscardPile);
        Assert.Contains(state.Log, line => line.Contains("judges [闪电]"));
        Assert.Equal(GameWinner.None, state.Winner);
        Assert.Equal(1, state.CurrentPlayerId);
    }

    [Fact]
    public async Task Missed_lightning_moves_to_next_eligible_player()
    {
        var fixture = NewScenario(TopWithP0("shandian", "shan", "shan", "shan"));
        var engine = fixture.Engine;
        var state = engine.State;
        Assert.True(state.Player(0).Hand.Remove(1));
        state.Player(0).JudgmentArea.Add(1);
        var missCard = state.DrawPile.First(cardId => state.Card(cardId).Suit == Suit.Heart);
        PutOnTop(state, missCard);

        await engine.PlayTurnAsync();

        Assert.Equal(5, state.Player(0).Hp);
        Assert.Empty(state.Player(0).JudgmentArea);
        Assert.Equal(new[] { 1 }, state.Player(1).JudgmentArea.ToArray());
        Assert.Contains(missCard, state.DiscardPile);
        Assert.DoesNotContain(1, state.DiscardPile);
        Assert.Equal(GameWinner.None, state.Winner);
    }
}
