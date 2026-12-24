using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class RemainingTrickTests
{
    private static readonly Identity[] Identities =
    [
        Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Rebel, Identity.Renegade,
    ];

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

    private static PlayerDecision EndPhase(PlayPhaseRequest request) =>
        PlayerDecision.Option(request.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);

    private static RespondAgent PlayOptionThenEnd(int cardId, params int[] targetIds) =>
        new(request =>
        {
            if (request is not PlayPhaseRequest play)
            {
                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
            }

            var option = play.Options.FirstOrDefault(candidate =>
                candidate.Kind == PlayOptionKind.UseCard &&
                candidate.CardId == cardId &&
                candidate.TargetIds.SequenceEqual(targetIds));
            return option is not null
                ? PlayerDecision.Option(option.Id)
                : EndPhase(play);
        });

    [Fact]
    public async Task Tiesuo_toggles_chain_state_for_one_or_two_targets()
    {
        var fixture = NewScenario(
            TopFor(["tiesuo", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            i => i == 0 ? PlayOptionThenEnd(1, 1, 2) : new PickFirstAgent());
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.True(state.Player(1).IsChained);
        Assert.True(state.Player(2).IsChained);
        Assert.False(state.Player(0).IsChained);
        Assert.False(state.Player(3).IsChained);
        Assert.False(state.Player(4).IsChained);
        Assert.Contains(1, state.DiscardPile);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Tiesuo_can_be_recast_to_draw_one()
    {
        var fixture = NewScenario(
            TopFor(["tiesuo", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play when play.Options.Any(option =>
                            option.Kind == PlayOptionKind.UseCard &&
                            option.CardId == 1 &&
                            option.TargetIds.Count == 0):
                            return PlayerDecision.Option(play.Options.Single(option =>
                                option.Kind == PlayOptionKind.UseCard &&
                                option.CardId == 1 &&
                                option.TargetIds.Count == 0).Id);
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.All(state.Players, player => Assert.False(player.IsChained));
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Equal(39, state.DrawPile.Count); // 40 after draw phase, -1 recast, +1 recast draw
        Assert.Equal(2, state.DiscardPile.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Fire_slash_damage_spreads_among_chained_players_and_unchains_them()
    {
        var fixture = NewScenario(
            TopFor(["huosha", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            i => i == 0 ? PlayOptionThenEnd(1, 1) : new PickFirstAgent());
        var state = fixture.Engine.State;
        state.Player(1).IsChained = true;
        state.Player(2).IsChained = true;
        state.Player(3).IsChained = true;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(3, state.Player(2).Hp);
        Assert.Equal(3, state.Player(3).Hp);
        Assert.Equal(3, state.Player(4).Hp);
        Assert.False(state.Player(1).IsChained);
        Assert.False(state.Player(2).IsChained);
        Assert.False(state.Player(3).IsChained);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Normal_slash_damage_does_not_propagate_and_keeps_chain_state()
    {
        var fixture = NewScenario(
            TopFor(["sha", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            i => i == 0 ? PlayOptionThenEnd(1, 1) : new PickFirstAgent());
        var state = fixture.Engine.State;
        state.Player(1).IsChained = true;
        state.Player(2).IsChained = true;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(4, state.Player(2).Hp);
        Assert.True(state.Player(1).IsChained);
        Assert.True(state.Player(2).IsChained);
    }

    [Fact]
    public async Task Huogong_deals_fire_damage_if_user_discards_a_matching_suit()
    {
        var fixture = NewScenario(
            TopFor(["huogong", "sha", "shan", "shan"], ["tao", "shan", "tao", "tao"]),
            i => i switch
            {
                0 => new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play when play.Options.Any(option =>
                            option.Kind == PlayOptionKind.UseCard &&
                            option.CardId == 1 &&
                            option.TargetIds.SequenceEqual(new[] { 1 })):
                            return PlayerDecision.Option(play.Options.Single(option =>
                                option.Kind == PlayOptionKind.UseCard &&
                                option.CardId == 1 &&
                                option.TargetIds.SequenceEqual(new[] { 1 })).Id);
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds[0]);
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

                    Assert.Contains("火攻", choose.Prompt);
                    Assert.Contains("展示", choose.Prompt);
                    Assert.Contains(6, choose.CandidateCardIds); // id 6: heart 手牌
                    return PlayerDecision.Cards(6);
                }),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp); // 1 fire damage
        Assert.Equal(4, state.Player(1).Hand.Count); // revealed card stays in hand
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(2, state.DiscardPile); // matching heart card discarded
        Assert.Empty(state.ProcessingArea);
        var agent0 = Assert.IsType<RespondAgent>(fixture.Agents[0]);
        Assert.Contains(
            agent0.Requests.OfType<ChooseCardsRequest>(),
            request => request.Prompt.Contains("同花色"));
    }

    [Fact]
    public async Task Huogong_deals_no_damage_if_user_declines_to_discard()
    {
        var fixture = NewScenario(
            TopFor(["huogong", "sha", "shan", "shan"], ["tao", "shan", "tao", "tao"]),
            i => i switch
            {
                0 => new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play when play.Options.Any(option =>
                            option.Kind == PlayOptionKind.UseCard && option.CardId == 1):
                            return PlayerDecision.Option(play.Options.Single(option =>
                                option.Kind == PlayOptionKind.UseCard &&
                                option.CardId == 1 &&
                                option.TargetIds.SequenceEqual(new[] { 1 })).Id);
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseCardsRequest choose when choose.Prompt.Contains("同花色"):
                            return PlayerDecision.Cancel();
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }),
                1 => new RespondAgent(request => request is ChooseCardsRequest
                    ? PlayerDecision.Cards(6)
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}")),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(1).Hp);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.DoesNotContain(2, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Jiedao_makes_the_weapon_holder_use_slash_on_the_chosen_target()
    {
        var fixture = NewScenario(
            TopFor(["jiedao", "shan", "shan", "shan"], ["qinglong", "sha", "tao", "tao"]),
            i => i switch
            {
                0 => PlayOptionThenEnd(1, 1, 2),
                1 => new RespondAgent(request =>
                {
                    if (request is not ChooseCardsRequest choose)
                    {
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }

                    Assert.Contains("借刀杀人", choose.Prompt);
                    Assert.Contains("杀", choose.Prompt);
                    return PlayerDecision.Cards(6);
                }),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;
        Assert.True(state.Player(1).Hand.Remove(5));
        state.Player(1).Equipment[EquipSlot.Weapon] = 5; // 青龙偃月刀, range 3

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(2).Hp); // P1 used its 杀 on P2
        Assert.Equal(2, state.Player(1).Hand.Count);
        Assert.Equal(5, state.Player(1).Equipment[EquipSlot.Weapon]); // weapon stays
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(6, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Jiedao_gives_the_weapon_to_the_user_when_holder_declines()
    {
        var fixture = NewScenario(
            TopFor(["jiedao", "shan", "shan", "shan"], ["qinglong", "sha", "tao", "tao"]),
            i => i switch
            {
                0 => new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play when play.Options.Any(option =>
                            option.Kind == PlayOptionKind.UseCard &&
                            option.CardId == 1 &&
                            option.TargetIds.SequenceEqual(new[] { 1, 2 })):
                            return PlayerDecision.Option(play.Options.Single(option =>
                                option.Kind == PlayOptionKind.UseCard &&
                                option.CardId == 1 &&
                                option.TargetIds.SequenceEqual(new[] { 1, 2 })).Id);
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }),
                1 => new RespondAgent(request => request is ChooseCardsRequest
                    ? PlayerDecision.Cancel()
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}")),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;
        Assert.True(state.Player(1).Hand.Remove(5));
        state.Player(1).Equipment[EquipSlot.Weapon] = 5;
        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(2).Hp); // no 杀 was used
        Assert.False(state.Player(1).Equipment.ContainsKey(EquipSlot.Weapon));
        Assert.Contains(5, state.Player(0).Hand);
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
        var agent1 = Assert.IsType<RespondAgent>(fixture.Agents[1]);
        Assert.Single(agent1.Requests.OfType<ChooseCardsRequest>());
    }
}
