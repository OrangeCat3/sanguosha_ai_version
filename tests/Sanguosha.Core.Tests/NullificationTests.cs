using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class NullificationTests
{
    private static readonly Identity[] Identities =
    [
        Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Rebel, Identity.Renegade,
    ];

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

    private static List<string> TopFor(IReadOnlyList<string> p0Hand, IReadOnlyList<string> p1Hand)
    {
        var list = p0Hand.Concat(p1Hand).ToList();
        while (list.Count < 20)
        {
            list.Add("tao");
        }

        list.Add("shan");
        list.Add("shan");
        return list;
    }

    private static PlayerDecision EndPhase(PlayPhaseRequest request) =>
        PlayerDecision.Option(request.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);

    [Fact]
    public async Task Wuxie_nullifies_wuzhong_and_prevents_its_extra_draw()
    {
        var fixture = NewScenario(
            TopFor(
                ["wuzhong", "shan", "shan", "shan"],
                ["wuxie", "tao", "tao", "tao"]),
            i => i switch
            {
                0 => new RespondAgent(request =>
                {
                    if (request is PlayPhaseRequest play)
                    {
                        return play.Options.Any(option =>
                            option.Kind == PlayOptionKind.UseCard && option.CardId == 1)
                            ? PlayerDecision.Option(play.Options.Single(option =>
                                option.Kind == PlayOptionKind.UseCard && option.CardId == 1).Id)
                            : EndPhase(play);
                    }

                    throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                }),
                1 => new RespondAgent(request =>
                {
                    if (request is ChooseCardsRequest choose)
                    {
                        return PlayerDecision.Cards(choose.CandidateCardIds[0]);
                    }

                    throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                }),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        // Only the normal draw-phase cards were drawn: no +2 from 无中生有.
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Equal(40, state.DrawPile.Count);
        Assert.Equal(2, state.DiscardPile.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(5, state.DiscardPile);
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.Empty(state.ProcessingArea);

        var agent1 = Assert.IsType<RespondAgent>(fixture.Agents[1]);
        var request = Assert.Single(agent1.Requests.OfType<ChooseCardsRequest>());
        Assert.Contains("无懈可击", request.Prompt);
        Assert.Contains("无中生有", request.Prompt);
        Assert.Equal(new[] { 5 }, request.CandidateCardIds);
    }

    [Fact]
    public async Task Another_wuxie_can_counter_a_nullification_and_restore_wuzhong()
    {
        var fixture = NewScenario(
            TopFor(
                ["wuzhong", "wuxie", "shan", "shan"],
                ["wuxie", "tao", "tao", "tao"]),
            i => i switch
            {
                0 => new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            if (play.Options.Any(option =>
                                    option.Kind == PlayOptionKind.UseCard && option.CardId == 1))
                            {
                                return PlayerDecision.Option(play.Options.Single(option =>
                                    option.Kind == PlayOptionKind.UseCard && option.CardId == 1).Id);
                            }

                            return EndPhase(play);
                        case ChooseCardsRequest choose when choose.AllowCancel:
                            // Counter a previous 无懈可击, but do not nullify our own 无中生有.
                            return choose.Prompt.Contains("上一张")
                                ? PlayerDecision.Cards(choose.CandidateCardIds[0])
                                : PlayerDecision.Cancel();
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }),
                1 => new RespondAgent(request =>
                {
                    if (request is not ChooseCardsRequest choose)
                    {
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }

                    return choose.Prompt.Contains("上一张")
                        ? PlayerDecision.Cancel()
                        : PlayerDecision.Cards(choose.CandidateCardIds[0]);
                }),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        // The counter-counter restored 无中生有, so P0 drew 2 extra and then discarded 1.
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Equal(38, state.DrawPile.Count);
        Assert.Contains(1, state.DiscardPile); // 无中生有
        Assert.Contains(2, state.DiscardPile); // P0's counter 无懈可击
        Assert.Contains(5, state.DiscardPile); // P1's 无懈可击
        Assert.Equal(4, state.DiscardPile.Count); // + one discard-phase card
        Assert.DoesNotContain(2, state.Player(0).Hand);
        Assert.DoesNotContain(5, state.Player(1).Hand);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Wuxie_nullifies_wanjian_only_for_the_responding_target()
    {
        var fixture = NewScenario(
            TopFor(
                ["wanjian", "shan", "shan", "shan"],
                ["wuxie", "tao", "tao", "tao"]),
            i => i switch
            {
                0 => new RespondAgent(request =>
                {
                    if (request is not PlayPhaseRequest play)
                    {
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }

                    return play.Options.Any(option =>
                        option.Kind == PlayOptionKind.UseCard && option.CardId == 1)
                        ? PlayerDecision.Option(play.Options.Single(option =>
                            option.Kind == PlayOptionKind.UseCard && option.CardId == 1).Id)
                        : EndPhase(play);
                }),
                1 => new RespondAgent(request =>
                {
                    if (request is not ChooseCardsRequest choose)
                    {
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }

                    return PlayerDecision.Cards(choose.CandidateCardIds[0]);
                }),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(1).Hp); // 无懈可击 protected P1
        Assert.Equal(3, state.Player(2).Hp); // P2 took 1
        Assert.Equal(3, state.Player(3).Hp);
        Assert.Equal(2, state.Player(4).Hp);
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.Equal(2, state.DiscardPile.Count); // 万箭齐发 + P1's 无懈可击
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(5, state.DiscardPile);
        var agent1 = Assert.IsType<RespondAgent>(fixture.Agents[1]);
        var request = Assert.Single(agent1.Requests.OfType<ChooseCardsRequest>());
        Assert.Contains("无懈可击", request.Prompt);
        Assert.Contains("万箭齐发", request.Prompt);
    }

    [Fact]
    public async Task Lebu_enters_judgment_area_without_wuxie_and_is_nullified_before_judging()
    {
        var p1WuxieAskedDuringP0Turn = false;
        var p1PlayPhaseReached = false;
        var fixture = NewScenario(
            TopFor(
                ["lebu", "shan", "shan", "shan"],
                ["wuxie", "tao", "tao", "tao"]),
            i => i switch
            {
                0 => new RespondAgent(request =>
                {
                    if (request is not PlayPhaseRequest play)
                    {
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }

                    return play.Options.Any(option =>
                        option.Kind == PlayOptionKind.UseCard && option.CardId == 1)
                        ? PlayerDecision.Option(play.Options.Single(option =>
                            option.Kind == PlayOptionKind.UseCard &&
                            option.CardId == 1 &&
                            option.TargetIds.SequenceEqual(new[] { 1 })).Id)
                        : EndPhase(play);
                }),
                1 => new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseCardsRequest choose when choose.Prompt.Contains("无懈可击"):
                            if (choose.Prompt.Contains("乐不思蜀"))
                            {
                                return PlayerDecision.Cards(choose.CandidateCardIds[0]);
                            }

                            return PlayerDecision.Cancel();
                        case PlayPhaseRequest play:
                            p1PlayPhaseReached = true;
                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;

        // Turn 1 (P0): placing 【乐不思蜀】 must NOT ask for 【无懈可击】; it enters P1's judgment area directly.
        await fixture.Engine.PlayTurnAsync();
        var agent1 = Assert.IsType<RespondAgent>(fixture.Agents[1]);
        p1WuxieAskedDuringP0Turn = agent1.Requests.OfType<ChooseCardsRequest>().Any();
        Assert.False(p1WuxieAskedDuringP0Turn);
        Assert.Equal([1], state.Player(1).JudgmentArea);
        Assert.Contains(5, state.Player(1).Hand); // P1 still holds 【无懈可击】

        var drawCountBeforeP1Turn = state.DrawPile.Count;

        // Turn 2 (P1): Judgment phase asks 【无懈可击】 BEFORE flipping a judgment card.
        await fixture.Engine.PlayTurnAsync();

        Assert.True(p1PlayPhaseReached); // P1 was not skipped!
        Assert.Empty(state.Player(1).JudgmentArea);
        Assert.Contains(1, state.DiscardPile); // 【乐不思蜀】 discarded
        Assert.Contains(5, state.DiscardPile); // P1's 【无懈可击】 discarded
        Assert.Equal(drawCountBeforeP1Turn - 2, state.DrawPile.Count); // only 2 draw-phase cards, NO judgment card flipped!
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Shandian_nullified_in_judgment_phase_moves_to_next_player_without_judging()
    {
        var fixture = NewScenario(
            TopFor(
                ["shandian", "shan", "shan", "shan"],
                ["wuxie", "tao", "tao", "tao"]),
            i => i switch
            {
                0 => new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            return play.Options.Any(option =>
                                option.Kind == PlayOptionKind.UseCard && option.CardId == 1)
                                ? PlayerDecision.Option(play.Options.Single(option =>
                                    option.Kind == PlayOptionKind.UseCard && option.CardId == 1).Id)
                                : EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }),
                1 => new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseCardsRequest choose when choose.Prompt.Contains("无懈可击") && choose.Prompt.Contains("闪电"):
                            return PlayerDecision.Cards(choose.CandidateCardIds[0]);
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }),
                _ => new RespondAgent(request => request switch
                {
                    PlayPhaseRequest play => EndPhase(play),
                    ChooseCardsRequest choose when choose.AllowCancel => PlayerDecision.Cancel(),
                    ChooseCardsRequest choose => PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray()),
                    _ => PlayerDecision.Cancel(),
                }),
            });
        var state = fixture.Engine.State;

        // Place lightning directly into P1's judgment area to test P1's judgment phase.
        state.Player(0).Hand.Remove(1);
        state.Player(1).JudgmentArea.Add(1);
        state.CurrentPlayerId = 1;
        var drawBefore = state.DrawPile.Count;

        await fixture.Engine.PlayTurnAsync();

        // Lightning was nullified: no damage, no judgment card flipped, and lightning moved to P2!
        Assert.Equal(4, state.Player(1).Hp);
        Assert.Empty(state.Player(1).JudgmentArea);
        Assert.Equal([1], state.Player(2).JudgmentArea);
        Assert.Contains(5, state.DiscardPile); // P1's 【无懈可击】
        Assert.Equal(drawBefore - 2, state.DrawPile.Count); // only 2 draw-phase cards, NO judgment card
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Counter_nullification_in_judgment_phase_restores_lebu_judgment()
    {
        var p1PlayPhaseReached = false;
        var fixture = NewScenario(
            TopFor(
                ["lebu", "wuxie", "shan", "shan"],
                ["wuxie", "tao", "tao", "tao"]),
            i => i switch
            {
                0 => new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            return play.Options.Any(option =>
                                option.Kind == PlayOptionKind.UseCard && option.CardId == 1)
                                ? PlayerDecision.Option(play.Options.Single(option =>
                                    option.Kind == PlayOptionKind.UseCard &&
                                    option.CardId == 1 &&
                                    option.TargetIds.SequenceEqual(new[] { 1 })).Id)
                                : EndPhase(play);
                        case ChooseCardsRequest choose when choose.Prompt.Contains("上一张"):
                            // Counter P1's Wuxie to restore 【乐不思蜀】!
                            return PlayerDecision.Cards(choose.CandidateCardIds[0]);
                        case ChooseCardsRequest choose when choose.AllowCancel:
                            return PlayerDecision.Cancel();
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }),
                1 => new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseCardsRequest choose when choose.Prompt.Contains("乐不思蜀"):
                            return PlayerDecision.Cards(choose.CandidateCardIds[0]);
                        case PlayPhaseRequest play:
                            p1PlayPhaseReached = true;
                            return EndPhase(play);
                        case ChooseCardsRequest choose when choose.AllowCancel:
                            return PlayerDecision.Cancel();
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync(); // P0 places 【乐不思蜀】 on P1
        Assert.Equal([1], state.Player(1).JudgmentArea);

        // Make sure top card of draw pile is NOT a Heart so 【乐不思蜀】 hits!
        var nonHeart = state.DrawPile.First(id => state.Card(id).Suit != Sanguosha.Core.Cards.Suit.Heart);
        state.DrawPile.Remove(nonHeart);
        state.DrawPile.Insert(0, nonHeart);

        await fixture.Engine.PlayTurnAsync(); // P1 judges 【乐不思蜀】: P1 wuxies, P0 counter-wuxies -> judges & skips play phase

        Assert.False(p1PlayPhaseReached);
        Assert.Empty(state.Player(1).JudgmentArea);
        Assert.Contains(1, state.DiscardPile); // 【乐不思蜀】
        Assert.Contains(2, state.DiscardPile); // P0's counter 【无懈可击】
        Assert.Contains(5, state.DiscardPile); // P1's 【无懈可击】
        Assert.Contains(nonHeart, state.DiscardPile); // judgment card flipped
        Assert.Empty(state.ProcessingArea);
    }
}
