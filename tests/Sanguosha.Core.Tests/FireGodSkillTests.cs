using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class FireGodSkillTests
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

    private static PlayerDecision EndPhase(PlayPhaseRequest play) =>
        PlayerDecision.Option(play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);

    [Fact]
    public async Task Qixing_starts_with_seven_stars_and_can_swap_one_at_draw_phase_end()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["shenzhugeliang", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("七星（开局）"):
                            return PlayerDecision.Option("no");
                        case ChooseOptionRequest option when option.Prompt.Contains("七星：是否"):
                            return PlayerDecision.Option("yes");
                        case ChooseCardsRequest choose when choose.Prompt.Contains("交给『星』"):
                            return PlayerDecision.Cards(1);
                        case ChooseCardsRequest choose when choose.Prompt.Contains("换回手牌"):
                            return PlayerDecision.Cards(choose.CandidateCardIds[0]);
                        case ChooseOptionRequest option when option.Prompt.Contains("狂风") || option.Prompt.Contains("大雾"):
                            return PlayerDecision.Option("no");
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseCardsRequest choose when choose.Prompt.Contains("弃牌阶段"):
                            return PlayerDecision.Cards(choose.CandidateCardIds.Where(id => id != 21).Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Equal(7, state.Player(0).StarCards.Count);
        Assert.Equal(21, state.Player(0).StarCards[0]);
        Assert.Equal(28, state.DrawPile[0]);
        Assert.Contains("七星", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(7, state.Player(0).StarCards.Count);
        Assert.Contains(1, state.Player(0).StarCards);
        Assert.DoesNotContain(21, state.Player(0).StarCards);
        Assert.Contains(21, state.Player(0).Hand);
        Assert.DoesNotContain(1, state.Player(0).Hand);
        Assert.Equal(4, state.Player(0).Hand.Count); // hand limit is 4 HP (stars do NOT add to hand limit)
    }

    [Fact]
    public async Task Kuangfeng_marks_a_character_and_increases_fire_damage_until_next_turn()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["shenzhugeliang", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("七星"):
                            return PlayerDecision.Option("no");
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseCardsRequest choose when choose.Prompt.Contains("狂风"):
                            return PlayerDecision.Cards(choose.CandidateCardIds[0]);
                        case ChooseOptionRequest option when option.Prompt.Contains("狂风：是否"):
                            return PlayerDecision.Option("yes");
                        case ChooseOptionRequest option when option.Prompt.Contains("狂风：选择"):
                            return PlayerDecision.Option("target:1");
                        case ChooseOptionRequest option when option.Prompt.Contains("大雾"):
                            return PlayerDecision.Option("no");
                        case ChooseCardsRequest choose when choose.Prompt.Contains("弃牌阶段"):
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(6, state.Player(0).StarCards.Count);
        Assert.Contains(21, state.DiscardPile); // the star card discarded for 狂风
        Assert.Contains(1, state.Player(0).KuangfengTargets);
        Assert.Empty(state.Player(0).DawuTargets);

        await fixture.Engine.DealDamageAsync(2, 1, 1, DamageNature.Fire);
        Assert.Equal(2, state.Player(1).Hp); // 4 - (1 base + 1 狂风)
    }

    [Fact]
    public async Task Dawu_prevents_non_thunder_damage_on_chosen_character()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["shenzhugeliang", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("七星"):
                            return PlayerDecision.Option("no");
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseOptionRequest option when option.Prompt.Contains("狂风"):
                            return PlayerDecision.Option("no");
                        case ChooseOptionRequest option when option.Prompt.Contains("大雾：是否"):
                            return PlayerDecision.Option("yes");
                        case ChooseCardsRequest choose when choose.Prompt.Contains("大雾"):
                            return PlayerDecision.Cards(choose.CandidateCardIds[0]);
                        case ChooseOptionRequest option when option.Prompt.Contains("大雾：选择第 1 名"):
                            return PlayerDecision.Option("target:1");
                        case ChooseCardsRequest choose when choose.Prompt.Contains("弃牌阶段"):
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(6, state.Player(0).StarCards.Count);
        Assert.Contains(1, state.Player(0).DawuTargets);
        Assert.Empty(state.Player(0).KuangfengTargets);

        await fixture.Engine.DealDamageAsync(2, 1, 1, DamageNature.Fire);
        Assert.Equal(4, state.Player(1).Hp); // non-thunder damage prevented
        await fixture.Engine.DealDamageAsync(2, 1, 1, DamageNature.Thunder);
        Assert.Equal(3, state.Player(1).Hp); // thunder still gets through
    }

    [Fact]
    public async Task Yeyan_small_mode_deals_one_fire_damage_to_up_to_three_characters()
    {
        var usedYeyan = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["shenzhouyu", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            if (!usedYeyan)
                            {
                                usedYeyan = true;
                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.SkillId == "业炎").Id);
                            }

                            return EndPhase(play);
                        case ChooseOptionRequest option when option.Prompt.Contains("请选择发动方式"):
                            return PlayerDecision.Option("small");
                        case ChooseOptionRequest option when option.Prompt.Contains("第 1 名受到 1 点火焰伤害"):
                            return PlayerDecision.Option("target:1");
                        case ChooseOptionRequest option when option.Prompt.Contains("第 2 名受到 1 点火焰伤害"):
                            return PlayerDecision.Option("target:2");
                        case ChooseOptionRequest option when option.Prompt.Contains("第 3 名受到 1 点火焰伤害"):
                            return PlayerDecision.Option("done");
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("业炎", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(3, state.Player(2).Hp);
        Assert.Equal(4, state.Player(3).Hp);
        Assert.Equal(3, state.Player(4).Hp);
        Assert.Contains("业炎已用", state.Player(0).Flags);
        Assert.Equal(5, state.Player(0).Hp);
        Assert.Equal(5, state.Player(0).Hand.Count);
    }

    [Fact]
    public async Task Qixing_allows_opening_swap_before_first_turn()
    {
        var openingPrompted = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["shenzhugeliang", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("七星（开局）"):
                            openingPrompted = true;
                            return PlayerDecision.Option("yes");
                        case ChooseCardsRequest choose when choose.Prompt.Contains("交给『星』"):
                            return PlayerDecision.Cards(1, 2);
                        case ChooseCardsRequest choose when choose.Prompt.Contains("换回手牌"):
                            return PlayerDecision.Cards(choose.CandidateCardIds[0], choose.CandidateCardIds[1]);
                        case ChooseOptionRequest option when option.Prompt.Contains("七星：是否") ||
                                                             option.Prompt.Contains("狂风") ||
                                                             option.Prompt.Contains("大雾"):
                            return PlayerDecision.Option("no");
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseCardsRequest choose when choose.Prompt.Contains("弃牌阶段"):
                            return PlayerDecision.Cards(
                                choose.CandidateCardIds.Where(id => id != 21 && id != 22).Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.True(openingPrompted);
        Assert.Equal(7, state.Player(0).StarCards.Count);
        Assert.Contains(1, state.Player(0).StarCards);
        Assert.Contains(2, state.Player(0).StarCards);
        Assert.Contains(21, state.Player(0).Hand);
        Assert.Contains(22, state.Player(0).Hand);
    }

    [Fact]
    public async Task Yeyan_large_mode_supports_two_plus_one_split_damage()
    {
        var usedYeyan = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["shenzhouyu", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            if (!usedYeyan)
                            {
                                usedYeyan = true;
                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.SkillId == "业炎").Id);
                            }

                            return EndPhase(play);
                        case ChooseOptionRequest option when option.Prompt.Contains("请选择发动方式"):
                            return PlayerDecision.Option("large");
                        case ChooseOptionRequest option when option.Prompt.Contains("火焰伤害分配方式"):
                            return PlayerDecision.Option("split:2+1");
                        case ChooseOptionRequest option when option.Prompt.Contains("受到 2 点火焰伤害"):
                            return PlayerDecision.Option("target:1");
                        case ChooseOptionRequest option when option.Prompt.Contains("受到 1 点火焰伤害的第二名角色"):
                            return PlayerDecision.Option("target:2");
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        // Ensure P0 starts with 4 distinct suits (Spade, Heart, Club, Diamond).
        Assert.Equal(4, state.Player(0).Hand.Select(id => state.Card(id).Suit).Distinct().Count());
        var p0HpBefore = state.Player(0).Hp;
        var p1HpBefore = state.Player(1).Hp;
        var p2HpBefore = state.Player(2).Hp;

        await fixture.Engine.PlayTurnAsync();

        Assert.Contains("业炎已用", state.Player(0).Flags);
        Assert.Equal(p0HpBefore - 3, state.Player(0).Hp); // lost 3 HP for large 业炎
        Assert.Equal(p1HpBefore - 2, state.Player(1).Hp); // primary target took 2 fire damage
        Assert.Equal(p2HpBefore - 1, state.Player(2).Hp); // secondary target took 1 fire damage
    }
}
