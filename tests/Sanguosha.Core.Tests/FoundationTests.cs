using Sanguosha.Core.Cards;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Tests;

public class FoundationTests
{
    [Fact]
    public void Random_is_deterministic_for_same_seed()
    {
        var a = new GameRandom(12345);
        var b = new GameRandom(12345);
        for (var i = 0; i < 50; i++)
        {
            Assert.Equal(a.NextUInt64(), b.NextUInt64());
        }
    }

    [Fact]
    public void Shuffle_is_a_deterministic_permutation()
    {
        var first = Enumerable.Range(0, 60).ToList();
        var second = Enumerable.Range(0, 60).ToList();

        new GameRandom(7).Shuffle(first);
        new GameRandom(7).Shuffle(second);

        Assert.Equal(first, second);
        Assert.Equal(60, first.Distinct().Count());
        Assert.Equal(Enumerable.Range(0, 60), first.OrderBy(x => x));
        Assert.NotEqual(Enumerable.Range(0, 60), first);
    }

    [Fact]
    public void NextInt_rejects_non_positive_bound()
    {
        var random = new GameRandom(1);
        Assert.Throws<ArgumentOutOfRangeException>(() => random.NextInt(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => random.NextInt(-3));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(8)]
    public void Identity_deal_has_correct_composition(int playerCount)
    {
        var random = new GameRandom(2026);
        var lordSeats = new HashSet<int>();

        for (var round = 0; round < 300; round++)
        {
            var identities = IdentityDealer.Deal(playerCount, random);
            Assert.Equal(playerCount, identities.Length);
            Assert.Equal(1, identities.Count(x => x == Identity.Lord));
            Assert.Equal(1, identities.Count(x => x == Identity.Renegade));

            if (playerCount == 5)
            {
                Assert.Equal(1, identities.Count(x => x == Identity.Loyalist));
                Assert.Equal(2, identities.Count(x => x == Identity.Rebel));
            }
            else
            {
                Assert.Equal(2, identities.Count(x => x == Identity.Loyalist));
                Assert.Equal(4, identities.Count(x => x == Identity.Rebel));
            }

            lordSeats.Add(Array.IndexOf(identities, Identity.Lord));
        }

        // Lord position must actually be shuffled, not always seat 0.
        Assert.True(lordSeats.Count > 1);
    }

    [Fact]
    public void Unsupported_player_count_is_rejected()
    {
        Assert.Throws<NotSupportedException>(() => IdentityDealer.Deal(6, new GameRandom(1)));
        Assert.False(IdentityDealer.IsSupported(6));
    }

    [Fact]
    public void General_roster_has_expected_counts()
    {
        var all = GeneralCatalog.All;
        Assert.Equal(76, all.Count);
        Assert.Equal(76, all.Select(g => g.Id).Distinct().Count());

        Assert.Equal(25, all.Count(g => g.Pack == GeneralPack.Standard));
        Assert.Equal(25, all.Count(g => g.Pack == GeneralPack.Standard && !g.IsGod));

        foreach (var pack in new[] { GeneralPack.Wind, GeneralPack.Fire, GeneralPack.Forest, GeneralPack.Mountain })
        {
            Assert.Equal(8, all.Count(g => g.Pack == pack && !g.IsGod));
            Assert.Equal(2, all.Count(g => g.Pack == pack && g.IsGod));
        }

        Assert.Equal(11, all.Count(g => g.Pack == GeneralPack.Yjcm2011 && !g.IsGod));
        Assert.Equal(68, all.Count(g => !g.IsGod));
        Assert.Equal(8, all.Count(g => g.IsGod));
    }

    [Fact]
    public void General_metadata_spot_checks()
    {
        var caocao = GeneralCatalog.Get("caocao");
        Assert.Equal("曹操", caocao.Name);
        Assert.Equal(Kingdom.Wei, caocao.Kingdom);
        Assert.Equal(4, caocao.MaxHp);
        Assert.Equal(["奸雄", "护驾"], caocao.Skills.ToArray());

        var dongzhuo = GeneralCatalog.Get("dongzhuo");
        Assert.Equal(8, dongzhuo.MaxHp);
        Assert.Equal(GeneralPack.Forest, dongzhuo.Pack);

        var shenzhaoyun = GeneralCatalog.Get("shenzhaoyun");
        Assert.True(shenzhaoyun.IsGod);
        Assert.Equal(Kingdom.God, shenzhaoyun.Kingdom);
        Assert.Equal(2, shenzhaoyun.MaxHp);
        Assert.Equal(GeneralPack.Mountain, shenzhaoyun.Pack);
    }

    [Fact]
    public void Card_catalog_contains_core_cards()
    {
        Assert.Equal(CardCategory.Basic, CardCatalog.Get("sha").Category);
        Assert.Equal(CardCategory.DelayedTrick, CardCatalog.Get("lebu").Category);
        Assert.Equal(EquipSlot.Weapon, CardCatalog.Get("zhuge").EquipSlot);
        Assert.Equal(EquipSlot.Armor, CardCatalog.Get("bagua").EquipSlot);
        Assert.Equal(EquipSlot.OffensiveHorse, CardCatalog.Get("chitu").EquipSlot);
        Assert.Equal(EquipSlot.DefensiveHorse, CardCatalog.Get("dilu").EquipSlot);
        Assert.Equal(CardColor.Red, Suit.Heart.Color());
        Assert.Equal(CardColor.Black, Suit.Spade.Color());
    }
}
