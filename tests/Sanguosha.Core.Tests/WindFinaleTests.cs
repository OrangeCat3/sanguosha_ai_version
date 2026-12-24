using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class WindFinaleTests
{
    private static readonly Identity[] Identities =
    [
        Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Rebel, Identity.Renegade,
    ];

    private static List<string> TopFor(
        IReadOnlyList<string> p0Hand,
        IReadOnlyList<string> p1Hand,
        int extraDrawCards = 2)
    {
        var list = p0Hand.Concat(p1Hand).ToList();
        while (list.Count < 20)
        {
            list.Add("shan");
        }

        for (var i = 0; i < extraDrawCards; i++)
        {
            list.Add("tao");
        }

        return list;
    }

    private static GameFixture NewScenario(
        IReadOnlyList<string> topCards,
        IReadOnlyList<string> generalIds,
        Func<int, IPlayerAgent>? agentFactory = null)
    {
        var deck = TestDecks.FromDefinitions(topCards.Concat(Enumerable.Repeat("shan", 80)).ToArray());
        return TestGames.NewGame(
            players: 5,
            deck: deck,
            identities: Identities,
            shuffleDeck: false,
            generalIds: generalIds,
            agentFactory: agentFactory);
    }

    [Fact]
    public async Task Buqu_revives_zhoutai_once_with_a_unique_rank_card_from_the_deck()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["zhoutai", "sunquan", "liubei", "caocao", "diaochan"]);
        var state = fixture.Engine.State;
        Assert.Contains("不屈", state.Player(0).Skills);
        state.Player(0).Hp = 1;

        await fixture.Engine.DealDamageAsync(2, 0, 1);

        Assert.True(state.Player(0).Alive);
        Assert.Equal(1, state.Player(0).Hp); // restored to 1 by 不屈
        Assert.Equal(new[] { 21 }, state.Player(0).BuquCards.ToArray());
        Assert.DoesNotContain(21, state.DiscardPile);
        Assert.Contains(state.Log, line => line.Contains("不屈"));
    }

    [Fact]
    public async Task Wuhun_marks_damage_sources_and_kills_the_top_owner_on_death_if_judgment_is_not_peach()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"], extraDrawCards: 0),
            ["shenguanyu", "sunquan", "liubei", "caocao", "diaochan"]);
        var state = fixture.Engine.State;
        Assert.Contains("武魂", state.Player(0).Skills);

        await fixture.Engine.DealDamageAsync(1, 0, 1);
        await fixture.Engine.DealDamageAsync(1, 0, 1);
        Assert.Equal(2, state.Player(0).MengyanMarks[1]);
        Assert.Equal(4, state.Player(0).Hp); // 神关羽 as lord: 6 - 2

        state.Player(0).Hp = 1;
        await fixture.Engine.DealDamageAsync(1, 0, 1);

        Assert.False(state.Player(0).Alive);
        Assert.False(state.Player(1).Alive); // judged a 闪 -> not 桃/桃园结义 -> dies
        Assert.Equal(GameWinner.RebelSide, state.Winner);
        Assert.Equal(3, state.Player(0).MengyanMarks[1]);
        Assert.Contains(21, state.DiscardPile); // judgment card
    }

    [Fact]
    public async Task Wuhun_lets_dying_shenguanyu_choose_when_mengyan_marks_are_tied()
    {
        var askedForTieBreak = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"], extraDrawCards: 0),
            ["shenguanyu", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    if (request is ChooseOptionRequest option && option.Prompt.Contains("武魂：多名角色并列"))
                    {
                        askedForTieBreak = true;
                        Assert.Contains(option.Options, item => item.Id == "target:1");
                        Assert.Contains(option.Options, item => item.Id == "target:2");
                        return PlayerDecision.Option("target:2");
                    }

                    throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                }));
        var state = fixture.Engine.State;

        // Player 1 and Player 2 tie with 2 Mengyan marks each; Player 3 had 5 marks but is already dead.
        state.Player(0).MengyanMarks[1] = 2;
        state.Player(0).MengyanMarks[2] = 2;
        state.Player(0).MengyanMarks[3] = 5;
        state.Player(3).Alive = false;

        state.Player(0).Hp = 1;
        await fixture.Engine.DealDamageAsync(null, 0, 1);

        Assert.True(askedForTieBreak);
        Assert.False(state.Player(0).Alive);
        Assert.True(state.Player(1).Alive);  // not chosen
        Assert.False(state.Player(2).Alive); // chosen by dying 神关羽 and judged 闪 -> dies
    }

    [Fact]
    public async Task Wushen_treats_heart_cards_as_slash_without_range_limit()
    {
        var top = new List<string>
        {
            "shan", "shan", "shan", "shan", // P0 神关羽 (id2 is heart)
            "tao", "tao", "tao", "tao",     // P1
            "tao", "tao", "tao", "tao",     // P2 (distance 2 target)
            "tao", "tao", "tao", "tao",     // P3
            "tao", "tao", "tao", "tao",     // P4
            "tao", "tao",
        };
        var fixture = NewScenario(
            top,
            ["shenguanyu", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request => request is PlayPhaseRequest play
                    ? PlayerDecision.Option(
                        play.Options.FirstOrDefault(option =>
                            option.Kind == PlayOptionKind.UseCard &&
                            option.Variant == "wushen" &&
                            option.CardId == 2 &&
                            option.TargetIds.SequenceEqual(new[] { 2 }))?.Id
                        ?? play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id)
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}")));
        var state = fixture.Engine.State;
        Assert.Contains("武神", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(2).Hp); // out-of-range target on seat 2 was hit
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Contains(2, state.DiscardPile);
        Assert.DoesNotContain(2, state.Player(0).Hand);
    }

    [Fact]
    public async Task Shelue_takes_one_card_of_each_suit_from_five_revealed_cards()
    {
        var top = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            top.Add("shan");
        }

        top.Add("sha");     // id 21: spade
        top.Add("tao");     // id 22: heart
        top.Add("shan");    // id 23: club
        top.Add("jiu");     // id 24: diamond
        top.Add("wuzhong"); // id 25: spade (duplicate suit)
        var suitChoiceOptions = new List<string>();
        var fixture = NewScenario(
            top,
            ["sunquan", "shenlvmeng", "liubei", "caocao", "diaochan"],
            i => i != 1
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("涉猎") && option.Options.Any(x => x.Id == "yes"):
                            return PlayerDecision.Option("yes");
                        case ChooseOptionRequest option when option.Prompt.Contains("涉猎：请选择一张"):
                            suitChoiceOptions.AddRange(option.Options.Select(item => item.Id));
                            return PlayerDecision.Option("take:21");
                        case PlayPhaseRequest play:
                            return PlayerDecision.Option(
                                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.CurrentPlayerId = 1; // skip P0's turn to start right at 神吕蒙
        Assert.Contains("涉猎", state.Player(1).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(new[] { "take:21", "take:25" }, suitChoiceOptions.OrderBy(x => x).ToArray());
        Assert.Contains(25, state.DiscardPile); // unchosen spade goes to discard
        Assert.Equal(new[] { 22, 23, 24 }, state.Player(1).Hand.OrderBy(id => id).ToArray());
        Assert.Contains(state.Log, line => line.Contains("涉猎"));
    }

    [Fact]
    public async Task Gongxin_exposes_a_heart_card_and_discards_it()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["shenlvmeng", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("涉猎"):
                            return PlayerDecision.Option("no");
                        case PlayPhaseRequest play:
                            if (play.Options.Any(option => option.SkillId == "攻心"))
                            {
                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.SkillId == "攻心").Id);
                            }

                            return PlayerDecision.Option(
                                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseOptionRequest option when option.Prompt.Contains("攻心：选择一名其他角色"):
                            return PlayerDecision.Option("target:1");
                        case ChooseOptionRequest option when option.Prompt.Contains("红桃牌"):
                            return PlayerDecision.Option("heart:6");
                        case ChooseOptionRequest option when option.Prompt.Contains("攻心：将展示的"):
                            return PlayerDecision.Option("discard");
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("攻心", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.DoesNotContain(6, state.Player(1).Hand);
        Assert.Contains(6, state.DiscardPile);
        Assert.Contains("攻心", state.Player(0).UsedSkillsThisTurn);
        Assert.Equal(4, state.Player(0).Hand.Count);
    }

    [Fact]
    public async Task Guhuo_resolves_the_declared_card_when_nobody_challenges()
    {
        var fixture = NewScenario(
            TopFor(["wuzhong", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["yuji", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new RespondAgent(request => request is ChooseOptionRequest option && option.Prompt.Contains("蛊惑")
                    ? PlayerDecision.Option("no")
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"))
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            if (play.Options.Any(option => option.SkillId == "蛊惑"))
                            {
                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.SkillId == "蛊惑").Id);
                            }

                            return PlayerDecision.Option(
                                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseCardsRequest choose when choose.Prompt.Contains("蛊惑"):
                            return PlayerDecision.Cards(1);
                        case ChooseOptionRequest option when option.Prompt.Contains("蛊惑：声明"):
                            return PlayerDecision.Option("declare:wuzhong");
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("蛊惑", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains("蛊惑", state.Player(0).UsedSkillsThisTurn);
        Assert.Equal(4, state.Player(1).Hand.Count); // no challenge, no draw
        Assert.Contains(state.Log, line => line.Contains("uses [蛊惑]"));
    }

    [Fact]
    public async Task Guhuo_fake_card_voids_when_challenged_and_challengers_draw_one()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["yuji", "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case PlayPhaseRequest play:
                                if (play.Options.Any(option => option.SkillId == "蛊惑"))
                                {
                                    return PlayerDecision.Option(
                                        play.Options.Single(option => option.SkillId == "蛊惑").Id);
                                }

                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                            case ChooseCardsRequest choose when choose.Prompt.Contains("蛊惑"):
                                return PlayerDecision.Cards(1);
                            case ChooseOptionRequest option when option.Prompt.Contains("蛊惑：声明"):
                                return PlayerDecision.Option("declare:sha");
                            case ChooseCardsRequest choose:
                                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                            default:
                                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                        }
                    });
                }

                if (i == 1)
                {
                    return new RespondAgent(request => request is ChooseOptionRequest option && option.Prompt.Contains("蛊惑")
                        ? PlayerDecision.Option("yes")
                        : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
                }

                return new RespondAgent(request => request is ChooseOptionRequest option && option.Prompt.Contains("蛊惑")
                    ? PlayerDecision.Option("no")
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
            });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Equal(5, state.Player(1).Hand.Count); // challenged and drew 1 card
        Assert.Equal(4, state.Player(1).Hp); // fake challenge causes no damage
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains("蛊惑", state.Player(0).UsedSkillsThisTurn);
    }
}
