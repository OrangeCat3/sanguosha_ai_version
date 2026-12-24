using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class LastWeaponTests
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
        Func<int, IPlayerAgent>? agentFactory = null,
        IReadOnlyList<string>? generalIds = null,
        int initialHandSize = 4)
    {
        var definitions = topCards.Concat(Enumerable.Repeat("shan", 40)).ToArray();
        var deck = TestDecks.FromDefinitions(definitions);
        return TestGames.NewGame(
            players: 5,
            deck: deck,
            identities: Identities,
            shuffleDeck: false,
            agentFactory: agentFactory,
            generalIds: generalIds,
            initialHandSize: initialHandSize);
    }

    private static void EquipFromHand(GameState state, int playerId, int cardId, EquipSlot slot)
    {
        Assert.True(state.Player(playerId).Hand.Remove(cardId));
        state.Player(playerId).Equipment[slot] = cardId;
    }

    private static PlayerDecision EndPhase(PlayPhaseRequest request) =>
        PlayerDecision.Option(request.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);

    [Fact]
    public async Task Zhuque_fan_converts_normal_slash_to_fire_slash_and_bypasses_tengjia()
    {
        var fixture = NewScenario(
            TopFor(["zhuque", "sha", "shan", "shan"], ["tengjia", "tao", "tao", "tao"]),
            i => i switch
            {
                0 => new RespondAgent(request => request switch
                {
                    PlayPhaseRequest play => play.Options.FirstOrDefault(option =>
                        option.Kind == PlayOptionKind.UseCard &&
                        option.CardId == 2 &&
                        option.Variant == "fire" &&
                        option.TargetIds.SequenceEqual(new[] { 1 })) is { } fireSlash
                        ? PlayerDecision.Option(fireSlash.Id)
                        : EndPhase(play),
                    _ => throw new InvalidOperationException($"Unexpected {request.GetType().Name}"),
                }),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;
        EquipFromHand(state, 0, 1, EquipSlot.Weapon); // 朱雀羽扇
        EquipFromHand(state, 1, 5, EquipSlot.Armor);   // 藤甲

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(2, state.Player(1).Hp); // 4 - (1 base + 1 藤甲 fire bonus)
        Assert.Equal(1, state.Player(0).Equipment[EquipSlot.Weapon]);
        Assert.Contains(2, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
        var agent0 = Assert.IsType<RespondAgent>(fixture.Agents[0]);
        var firstRequest = agent0.Requests.OfType<PlayPhaseRequest>().First();
        var optionsForCard = firstRequest.Options
            .Where(option => option.Kind == PlayOptionKind.UseCard &&
                             option.CardId == 2 &&
                             option.TargetIds.SequenceEqual(new[] { 1 }))
            .ToArray();
        Assert.Contains(optionsForCard, option => option.Variant is null);
        Assert.Contains(optionsForCard, option => option.Variant == "fire");
    }

    [Fact]
    public async Task Cixiong_sword_offers_opposite_gender_target_discard_or_source_draw()
    {
        var fixture = NewScenario(
            TopFor(["cixiong", "sha", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            i => i switch
            {
                0 => new RespondAgent(request => request switch
                {
                    PlayPhaseRequest play => play.Options.FirstOrDefault(option =>
                        option.Kind == PlayOptionKind.UseCard &&
                        option.CardId == 2 &&
                        option.TargetIds.SequenceEqual(new[] { 1 })) is { } slash
                        ? PlayerDecision.Option(slash.Id)
                        : EndPhase(play),
                    ChooseOptionRequest => PlayerDecision.Option("yes"),
                    _ => throw new InvalidOperationException($"Unexpected {request.GetType().Name}"),
                }),
                1 => new RespondAgent(request => request switch
                {
                    ChooseOptionRequest => PlayerDecision.Option("discard"),
                    ChooseCardsRequest choose => PlayerDecision.Cards(choose.CandidateCardIds[0]),
                    _ => throw new InvalidOperationException($"Unexpected {request.GetType().Name}"),
                }),
                _ => new PickFirstAgent(),
            },
            generalIds: ["liubei", "sunshangxiang", "caocao", "guanyu", "diaochan"]);
        var state = fixture.Engine.State;
        EquipFromHand(state, 0, 1, EquipSlot.Weapon); // 雌雄双股剑

        await fixture.Engine.PlayTurnAsync();

        // P1 is 孙尚香 (3 HP): discards one hand card, then still takes 1 damage.
        Assert.Equal(2, state.Player(1).Hp);
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.DoesNotContain(5, state.Player(1).Hand);
        Assert.Contains(5, state.DiscardPile);
        Assert.Contains(2, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
        var agent0 = Assert.IsType<RespondAgent>(fixture.Agents[0]);
        Assert.Contains(agent0.Requests.OfType<ChooseOptionRequest>(), request =>
            request.Prompt.Contains("雌雄双股剑"));
        var agent1 = Assert.IsType<RespondAgent>(fixture.Agents[1]);
        Assert.Contains(agent1.Requests.OfType<ChooseOptionRequest>(), request =>
            request.Prompt.Contains("雌雄双股剑"));
    }

    [Fact]
    public async Task Zhangba_spear_uses_two_hand_cards_as_one_slash()
    {
        var fixture = NewScenario(
            TopFor(["zhangba", "shan", "tao", "shan"], ["tao", "tao", "tao", "tao"]),
            i => i == 0
                ? new RespondAgent(request =>
                {
                    if (request is not PlayPhaseRequest play)
                    {
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }

                    var option = play.Options.FirstOrDefault(candidate =>
                        candidate.Kind == PlayOptionKind.UseCard &&
                        candidate.Variant == "zhangba" &&
                        candidate.CardId == 2 &&
                        candidate.ExtraCardIds.SequenceEqual(new[] { 3 }) &&
                        candidate.TargetIds.SequenceEqual(new[] { 1 }));
                    return option is not null
                        ? PlayerDecision.Option(option.Id)
                        : EndPhase(play);
                })
                : new PickFirstAgent());
        var state = fixture.Engine.State;
        EquipFromHand(state, 0, 1, EquipSlot.Weapon); // 丈八蛇矛

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(1, state.ShaUsesThisPlayPhase);
        Assert.Equal(3, state.Player(0).Hand.Count);
        Assert.DoesNotContain(2, state.Player(0).Hand);
        Assert.DoesNotContain(3, state.Player(0).Hand);
        Assert.Contains(2, state.DiscardPile);
        Assert.Contains(3, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Fangtian_halberd_with_last_hand_card_can_target_two_players()
    {
        var fixture = NewScenario(
            ["fangtian", "sha"],
            i => i == 0
                ? new RespondAgent(request =>
                {
                    if (request is not PlayPhaseRequest play)
                    {
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }

                    if (play.Options.Any(option =>
                            option.Kind == PlayOptionKind.UseCard &&
                            option.CardId == 1 &&
                            option.TargetIds.Count == 0))
                    {
                        return PlayerDecision.Option(play.Options.Single(option =>
                            option.Kind == PlayOptionKind.UseCard &&
                            option.CardId == 1 &&
                            option.TargetIds.Count == 0).Id);
                    }

                    var multiTarget = play.Options.FirstOrDefault(option =>
                        option.Kind == PlayOptionKind.UseCard &&
                        option.CardId == 2 &&
                        option.TargetIds.SequenceEqual(new[] { 1, 2 }));
                    if (multiTarget is not null)
                    {
                        return PlayerDecision.Option(multiTarget.Id);
                    }

                    return EndPhase(play);
                })
                : new PickFirstAgent(),
            initialHandSize: 0);
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(1, state.Player(0).Equipment[EquipSlot.Weapon]);
        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(3, state.Player(2).Hp);
        Assert.Equal(4, state.Player(3).Hp);
        Assert.Equal(3, state.Player(4).Hp);
        Assert.Empty(state.Player(0).Hand);
        Assert.Equal(1, state.ShaUsesThisPlayPhase);
        Assert.Contains(2, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
    }
}
