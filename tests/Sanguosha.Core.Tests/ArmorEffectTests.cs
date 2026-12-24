using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class ArmorEffectTests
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
                (targetId < 0
                    ? candidate.TargetIds.Count == 0
                    : candidate.TargetIds.SequenceEqual(new[] { targetId })));
            return option is not null
                ? PlayerDecision.Option(option.Id)
                : PlayerDecision.Option(play.Options.Single(entry => entry.Kind == PlayOptionKind.EndPhase).Id);
        });

    private static void EquipFromHand(GameState state, int playerId, int cardId, EquipSlot slot)
    {
        Assert.True(state.Player(playerId).Hand.Remove(cardId));
        Assert.Equal(cardId, state.Card(cardId).Id);
        state.Player(playerId).Equipment[slot] = cardId;
    }

    [Fact]
    public async Task Renwang_shield_blocks_a_black_slash_completely()
    {
        var fixture = NewScenario(
            TopFor(["sha", "shan", "shan", "shan"], ["renwang", "tao", "tao", "tao"]),
            i => i == 0 ? PlayCardThenEnd(1, 1) : new PickFirstAgent());
        var state = fixture.Engine.State;
        EquipFromHand(state, 1, 5, EquipSlot.Armor); // card 1 is a black spade 杀, card 5 is 仁王盾

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(1).Hp);
        Assert.Contains(1, state.DiscardPile);
        Assert.Empty(Assert.IsType<PickFirstAgent>(fixture.Agents[1]).Requests);
    }

    [Fact]
    public async Task Tengjia_blocks_normal_slash_but_amplifies_fire_damage()
    {
        var normalFixture = NewScenario(
            TopFor(["sha", "shan", "shan", "shan"], ["tengjia", "tao", "tao", "tao"]),
            i => i == 0 ? PlayCardThenEnd(1, 1) : new PickFirstAgent());
        var normalState = normalFixture.Engine.State;
        EquipFromHand(normalState, 1, 5, EquipSlot.Armor);

        await normalFixture.Engine.PlayTurnAsync();

        Assert.Equal(4, normalState.Player(1).Hp);
        Assert.Empty(Assert.IsType<PickFirstAgent>(normalFixture.Agents[1]).Requests);

        var fireFixture = NewScenario(
            TopFor(["huosha", "shan", "shan", "shan"], ["tengjia", "tao", "tao", "tao"]),
            i => i == 0 ? PlayCardThenEnd(1, 1) : new PickFirstAgent());
        var fireState = fireFixture.Engine.State;
        EquipFromHand(fireState, 1, 5, EquipSlot.Armor);

        await fireFixture.Engine.PlayTurnAsync();

        Assert.Equal(2, fireState.Player(1).Hp); // 4 - (1 base + 1 from 藤甲)
    }

    [Fact]
    public async Task Tengjia_ignores_wanjian()
    {
        var fixture = NewScenario(
            TopFor(["wanjian", "shan", "shan", "shan"], ["tengjia", "tao", "tao", "tao"]),
            i => i == 0 ? PlayCardThenEnd(1, -1) : new PickFirstAgent());
        var state = fixture.Engine.State;
        EquipFromHand(state, 1, 5, EquipSlot.Armor);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(1).Hp);
        Assert.Equal(3, state.Player(2).Hp);
        Assert.Equal(3, state.Player(3).Hp);
        Assert.Equal(2, state.Player(4).Hp);
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.Empty(Assert.IsType<PickFirstAgent>(fixture.Agents[1]).Requests);
    }

    [Fact]
    public async Task Baiyin_lion_caps_damage_taken_to_one()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["baiyin", "tao", "tao", "tao"]));
        var state = fixture.Engine.State;
        EquipFromHand(state, 1, 5, EquipSlot.Armor);

        await fixture.Engine.DealDamageAsync(0, 1, 3);

        Assert.Equal(3, state.Player(1).Hp); // 4 - min(3, 1)
        Assert.True(state.Player(1).Alive);
    }
}
