using Sanguosha.Core.Cards;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class ClassicDeckTests
{
    private static readonly Identity[] FivePlayerIdentities =
    [
        Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Rebel, Identity.Renegade,
    ];

    private static readonly Dictionary<string, int> ExpectedCounts = new()
    {
        // Basic 85
        ["sha"] = 30,
        ["huosha"] = 5,
        ["leisha"] = 9,
        ["shan"] = 24,
        ["tao"] = 12,
        ["jiu"] = 5,

        // Tricks 50
        ["guohe"] = 6,
        ["shunshou"] = 5,
        ["wuzhong"] = 4,
        ["wuxie"] = 7,
        ["nanman"] = 3,
        ["lebu"] = 3,
        ["juedou"] = 3,
        ["shandian"] = 2,
        ["jiedao"] = 2,
        ["wugu"] = 2,
        ["wanjian"] = 1,
        ["taoyuan"] = 1,
        ["huogong"] = 3,
        ["tiesuo"] = 6,
        ["bingliang"] = 2,

        // Equipment 25
        ["zhuge"] = 2,
        ["bagua"] = 2,
        ["zhangba"] = 1,
        ["zhuahuangfeidian"] = 1,
        ["qinggang"] = 1,
        ["qinglong"] = 1,
        ["qilin"] = 1,
        ["jueying"] = 1,
        ["hanbing"] = 1,
        ["guanshi"] = 1,
        ["fangtian"] = 1,
        ["dilu"] = 1,
        ["dayuan"] = 1,
        ["cixiong"] = 1,
        ["chitu"] = 1,
        ["renwang"] = 1,
        ["zixing"] = 1,
        ["hualiu"] = 1,
        ["baiyin"] = 1,
        ["tengjia"] = 2,
        ["guding"] = 1,
        ["zhuque"] = 1,
    };

    [Fact]
    public void Military_deck_has_160_cards_and_expected_distribution()
    {
        var deck = ClassicDeck.CreateMilitaryStruggleDeck();

        Assert.Equal(160, deck.Count);
        Assert.Equal(160, deck.Select(card => card.Id).Distinct().Count());
        Assert.All(deck, card => Assert.NotNull(CardCatalog.Get(card.DefinitionId)));
        Assert.All(deck, card => Assert.InRange(card.Rank, 1, 13));

        var actual = deck
            .GroupBy(card => card.DefinitionId)
            .ToDictionary(group => group.Key, group => group.Count());

        Assert.Equal(ExpectedCounts.Count, actual.Count);
        foreach (var (definitionId, count) in ExpectedCounts)
        {
            Assert.True(actual.TryGetValue(definitionId, out var actualCount), $"missing card {definitionId}");
            Assert.Equal(count, actualCount);
        }

        Assert.DoesNotContain("muniu", actual.Keys);
        Assert.Equal(85, deck.Count(card => CardCatalog.Get(card.DefinitionId).Category == CardCategory.Basic));
        Assert.Equal(
            50,
            deck.Count(card => CardCatalog.Get(card.DefinitionId).Category is CardCategory.Trick or CardCategory.DelayedTrick));
        Assert.Equal(25, deck.Count(card => CardCatalog.Get(card.DefinitionId).Category == CardCategory.Equipment));
    }

    [Fact]
    public void Military_deck_contains_all_card_colors_and_a_range_of_ranks()
    {
        var deck = ClassicDeck.CreateMilitaryStruggleDeck();
        Assert.Equal(4, deck.Select(card => card.Suit).Distinct().Count());
        Assert.Equal(1, deck.Min(card => card.Rank));
        Assert.Equal(13, deck.Max(card => card.Rank));
        Assert.Contains(deck, card => card.Suit.Color() == CardColor.Red);
        Assert.Contains(deck, card => card.Suit.Color() == CardColor.Black);
    }

    [Fact]
    public void Full_classic_deck_can_be_dealt_into_a_game()
    {
        var fixture = TestGames.NewGame(
            players: 5,
            deck: ClassicDeck.CreateMilitaryStruggleDeck(),
            identities: FivePlayerIdentities,
            shuffleDeck: true);
        var state = fixture.Engine.State;

        Assert.Equal(160, state.Cards.Count);
        Assert.All(state.Players, player => Assert.Equal(4, player.Hand.Count));
        Assert.Equal(140, state.DrawPile.Count);
        Assert.Empty(state.DiscardPile);

        var totalInZones = state.Players.Sum(player => player.Hand.Count)
            + state.DrawPile.Count
            + state.DiscardPile.Count
            + state.ProcessingArea.Count;
        Assert.Equal(160, totalInZones);
    }

    [Fact]
    public void Weapon_ranges_are_in_the_catalog()
    {
        Assert.Equal(1, CardCatalog.Get("zhuge").WeaponRange);
        Assert.Equal(2, CardCatalog.Get("cixiong").WeaponRange);
        Assert.Equal(3, CardCatalog.Get("qinglong").WeaponRange);
        Assert.Equal(4, CardCatalog.Get("fangtian").WeaponRange);
        Assert.Equal(5, CardCatalog.Get("qilin").WeaponRange);
        Assert.Equal(4, CardCatalog.Get("zhuque").WeaponRange);
        Assert.Equal(2, CardCatalog.Get("guding").WeaponRange);
    }
}
