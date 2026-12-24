using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class MoreEquipmentTests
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

    private static RespondAgent PlayCardThenEnd(int cardId, int targetId) =>
        new(request =>
        {
            if (request is not PlayPhaseRequest play)
            {
                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
            }

            var option = play.Options.FirstOrDefault(candidate =>
                candidate.Kind == PlayOptionKind.UseCard &&
                candidate.CardId == cardId &&
                candidate.TargetIds.SequenceEqual(targetId < 0 ? Array.Empty<int>() : new[] { targetId }));
            return option is not null
                ? PlayerDecision.Option(option.Id)
                : PlayerDecision.Option(play.Options.Single(entry => entry.Kind == PlayOptionKind.EndPhase).Id);
        });

    private static void EquipFromHand(GameState state, int playerId, int cardId, EquipSlot slot)
    {
        Assert.True(state.Player(playerId).Hand.Remove(cardId));
        state.Player(playerId).Equipment[slot] = cardId;
    }

    [Fact]
    public async Task Bagua_red_judgment_dodges_slash_without_using_a_hand_shan()
    {
        var recastUsed = false;
        var shaUsed = false;
        var fixture = NewScenario(
            TopFor(["sha", "tiesuo", "shan", "shan"], ["bagua", "tao", "tao", "tao"]),
            i => i switch
            {
                0 => new RespondAgent(request =>
                {
                    if (request is not PlayPhaseRequest play)
                    {
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }

                    if (!recastUsed)
                    {
                        var recast = play.Options.FirstOrDefault(option =>
                            option.Kind == PlayOptionKind.UseCard &&
                            option.CardId == 2 &&
                            option.TargetIds.Count == 0);
                        if (recast is not null)
                        {
                            recastUsed = true;
                            return PlayerDecision.Option(recast.Id);
                        }
                    }

                    if (!shaUsed)
                    {
                        var slash = play.Options.FirstOrDefault(option =>
                            option.Kind == PlayOptionKind.UseCard &&
                            option.CardId == 1 &&
                            option.TargetIds.SequenceEqual(new[] { 1 }));
                        if (slash is not null)
                        {
                            shaUsed = true;
                            return PlayerDecision.Option(slash.Id);
                        }
                    }

                    return PlayerDecision.Option(play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                }),
                1 => new RespondAgent(request => request is ChooseOptionRequest
                    ? PlayerDecision.Option("yes")
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}")),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;
        EquipFromHand(state, 1, 5, EquipSlot.Armor); // 八卦阵

        await fixture.Engine.PlayTurnAsync();

        // P0 recast 铁索 (draws card 23, a club), shifting the 八卦阵 judgment to card 24 (diamond, red).
        Assert.Equal(4, state.Player(1).Hp);
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(2, state.DiscardPile);
        Assert.Contains(24, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
        var agent1 = Assert.IsType<RespondAgent>(fixture.Agents[1]);
        var question = Assert.Single(agent1.Requests.OfType<ChooseOptionRequest>());
        Assert.Contains("八卦阵", question.Prompt);
    }

    [Fact]
    public async Task Bagua_black_judgment_fails_and_target_takes_slash_damage()
    {
        var fixture = NewScenario(
            TopFor(["sha", "shan", "shan", "shan"], ["bagua", "tao", "tao", "tao"]),
            i => i switch
            {
                0 => PlayCardThenEnd(1, 1),
                1 => new RespondAgent(request => request is ChooseOptionRequest
                    ? PlayerDecision.Option("yes")
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}")),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;
        EquipFromHand(state, 1, 5, EquipSlot.Armor);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.Contains(23, state.DiscardPile); // club judgment
        Assert.Equal(5, state.Player(1).Equipment[EquipSlot.Armor]);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Qinggang_sword_ignores_armor_when_resolving_slash()
    {
        var fixture = NewScenario(
            TopFor(["qinggang", "sha", "shan", "shan"], ["tengjia", "tao", "tao", "tao"]),
            i => i == 0 ? PlayCardThenEnd(2, 1) : new PickFirstAgent());
        var state = fixture.Engine.State;
        EquipFromHand(state, 0, 1, EquipSlot.Weapon); // 青釭剑
        EquipFromHand(state, 1, 5, EquipSlot.Armor);   // 藤甲

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp); // would be blocked by 藤甲 without 青釭剑
        Assert.Equal(1, state.Player(0).Equipment[EquipSlot.Weapon]);
    }

    [Fact]
    public async Task Guding_blade_adds_one_damage_when_target_has_no_hand_cards()
    {
        var fixture = NewScenario(
            TopFor(["guding", "sha", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            i => i == 0 ? PlayCardThenEnd(2, 1) : new PickFirstAgent());
        var state = fixture.Engine.State;
        EquipFromHand(state, 0, 1, EquipSlot.Weapon); // 古锭刀
        var p1Hand = state.Player(1).Hand.ToArray();
        state.Player(1).Hand.Clear();
        state.DiscardPile.AddRange(p1Hand);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(2, state.Player(1).Hp); // 4 - (1 + 1)
        Assert.Empty(state.Player(1).Hand);
    }

    [Fact]
    public async Task Losing_baiyin_lion_heals_its_owner_by_one()
    {
        var used = false;
        var fixture = NewScenario(
            TopFor(["guohe", "shan", "shan", "shan"], ["baiyin", "tao", "tao", "tao"]),
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play when !used:
                            used = true;
                            return PlayerDecision.Option(play.Options.Single(option =>
                                option.Kind == PlayOptionKind.UseCard &&
                                option.CardId == 1 &&
                                option.TargetIds.SequenceEqual(new[] { 1 })).Id);
                        case PlayPhaseRequest play:
                            return PlayerDecision.Option(play.Options.Single(option =>
                                option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseTargetCardRequest choose:
                            return PlayerDecision.Option(choose.Options.Single(option =>
                                option.Id == "equipment:Armor").Id);
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        EquipFromHand(state, 1, 5, EquipSlot.Armor); // 白银狮子
        state.Player(1).Hp = 2;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp); // 2 + 1 from losing 白银狮子
        Assert.False(state.Player(1).Equipment.ContainsKey(EquipSlot.Armor));
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(5, state.DiscardPile);
    }
}
