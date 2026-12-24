using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class WeaponEffectTests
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

    private static void EquipFromHand(GameState state, int playerId, int cardId, EquipSlot slot)
    {
        Assert.True(state.Player(playerId).Hand.Remove(cardId));
        state.Player(playerId).Equipment[slot] = cardId;
    }

    private static PlayerDecision EndPhase(PlayPhaseRequest request) =>
        PlayerDecision.Option(request.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);

    [Fact]
    public async Task Qinglong_weapon_allows_another_slash_after_target_dodges()
    {
        var fixture = NewScenario(
            TopFor(["qinglong", "sha", "sha", "shan"], ["shan", "tao", "tao", "tao"]),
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
                    ChooseCardsRequest choose => PlayerDecision.Cards(choose.CandidateCardIds[0]),
                    _ => throw new InvalidOperationException($"Unexpected {request.GetType().Name}"),
                }),
                1 => new RespondAgent(request => request is ChooseCardsRequest choose
                    ? PlayerDecision.Cards(choose.CandidateCardIds[0])
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}")),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;
        EquipFromHand(state, 0, 1, EquipSlot.Weapon); // 青龙偃月刀

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp); // dodged the first 杀, took the follow-up 杀
        Assert.Equal(1, state.ShaUsesThisPlayPhase); // follow-up does not count toward the play-phase limit
        Assert.Equal(3, state.Player(0).Hand.Count);
        Assert.Equal(1, state.Player(0).Equipment[EquipSlot.Weapon]);
        Assert.Contains(2, state.DiscardPile);
        Assert.Contains(3, state.DiscardPile);
        Assert.Contains(5, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
        var agent0 = Assert.IsType<RespondAgent>(fixture.Agents[0]);
        Assert.Contains(
            agent0.Requests.OfType<ChooseCardsRequest>(),
            request => request.Prompt.Contains("青龙偃月刀"));
    }

    [Fact]
    public async Task Qilin_bow_can_discard_a_horse_after_slash_damage()
    {
        var fixture = NewScenario(
            TopFor(["qilin", "sha", "shan", "shan"], ["dilu", "tao", "tao", "tao"]),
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
                    ChooseOptionRequest => PlayerDecision.Option("DefensiveHorse"),
                    _ => throw new InvalidOperationException($"Unexpected {request.GetType().Name}"),
                }),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;
        EquipFromHand(state, 0, 1, EquipSlot.Weapon);     // 麒麟弓
        EquipFromHand(state, 1, 5, EquipSlot.DefensiveHorse); // 的卢

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.False(state.Player(1).Equipment.ContainsKey(EquipSlot.DefensiveHorse));
        Assert.Contains(5, state.DiscardPile);
        Assert.Equal(1, state.Player(0).Equipment[EquipSlot.Weapon]);
        var agent0 = Assert.IsType<RespondAgent>(fixture.Agents[0]);
        var question = Assert.Single(agent0.Requests.OfType<ChooseOptionRequest>());
        Assert.Contains("麒麟弓", question.Prompt);
    }

    [Fact]
    public async Task Hanbing_sword_prevents_damage_and_discards_two_cards_from_target()
    {
        var fixture = NewScenario(
            TopFor(["hanbing", "sha", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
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
                    ChooseTargetCardRequest choose => PlayerDecision.Option(
                        choose.Options.First(option => option.Zone == TargetCardZone.Hand).Id),
                    _ => throw new InvalidOperationException($"Unexpected {request.GetType().Name}"),
                }),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;
        EquipFromHand(state, 0, 1, EquipSlot.Weapon); // 寒冰剑

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(1).Hp); // damage prevented
        Assert.Equal(2, state.Player(1).Hand.Count); // 4 - 2 discarded
        Assert.DoesNotContain(5, state.Player(1).Hand);
        Assert.DoesNotContain(6, state.Player(1).Hand);
        Assert.Contains(5, state.DiscardPile);
        Assert.Contains(6, state.DiscardPile);
        Assert.Contains(2, state.DiscardPile); // the 杀 itself
        Assert.Empty(state.ProcessingArea);
        var agent0 = Assert.IsType<RespondAgent>(fixture.Agents[0]);
        Assert.Equal(2, agent0.Requests.OfType<ChooseTargetCardRequest>().Count());
    }

    [Fact]
    public async Task Guanshi_axe_forces_slash_damage_after_discarding_two_cards()
    {
        var fixture = NewScenario(
            TopFor(["guanshi", "sha", "shan", "shan"], ["shan", "tao", "tao", "tao"]),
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
                    ChooseCardsRequest choose => PlayerDecision.Cards(
                        choose.CandidateCardIds.Take(2).ToArray()),
                    _ => throw new InvalidOperationException($"Unexpected {request.GetType().Name}"),
                }),
                1 => new RespondAgent(request => request is ChooseCardsRequest choose
                    ? PlayerDecision.Cards(choose.CandidateCardIds[0])
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}")),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;
        EquipFromHand(state, 0, 1, EquipSlot.Weapon); // 贯石斧

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp); // 闪 was dodged but 贯石斧 forced the damage
        Assert.Equal(2, state.Player(0).Hand.Count);
        Assert.Equal(1, state.Player(0).Equipment[EquipSlot.Weapon]);
        Assert.Contains(2, state.DiscardPile); // 杀
        Assert.Contains(3, state.DiscardPile); // cost card 1
        Assert.Contains(4, state.DiscardPile); // cost card 2
        Assert.Contains(5, state.DiscardPile); // P1's 闪
        Assert.Empty(state.ProcessingArea);
        var agent0 = Assert.IsType<RespondAgent>(fixture.Agents[0]);
        Assert.Contains(
            agent0.Requests.OfType<ChooseCardsRequest>(),
            request => request.Prompt.Contains("贯石斧"));
    }
}
