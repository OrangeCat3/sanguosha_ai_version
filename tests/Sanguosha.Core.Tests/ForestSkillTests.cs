using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class ForestSkillTests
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
    public async Task Xingshang_obtains_all_cards_of_a_dying_character()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["caopi", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request => request is ChooseOptionRequest option && option.Prompt.Contains("行殇")
                    ? PlayerDecision.Option("yes")
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}")));
        var state = fixture.Engine.State;
        state.Player(1).Hp = 1;
        Assert.Contains("行殇", state.Player(0).Skills);

        await fixture.Engine.DealDamageAsync(2, 1, 1);

        Assert.False(state.Player(1).Alive);
        Assert.Empty(state.Player(1).Hand);
        Assert.Equal(8, state.Player(0).Hand.Count); // 4 initial + all 4 of the dead player's cards
        Assert.Contains(5, state.Player(0).Hand);
        Assert.Contains(8, state.Player(0).Hand);
        Assert.DoesNotContain(5, state.DiscardPile);
    }

    [Fact]
    public async Task Fangzhu_draws_and_flips_target_after_caopi_takes_damage()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["caopi", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("放逐：是否"):
                            return PlayerDecision.Option("yes");
                        case ChooseOptionRequest option when option.Prompt.Contains("放逐：选择一名其他角色"):
                            return PlayerDecision.Option("target:1");
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("放逐", state.Player(0).Skills);

        await fixture.Engine.DealDamageAsync(2, 0, 1);

        Assert.Equal(3, state.Player(0).Hp);
        Assert.Equal(5, state.Player(1).Hand.Count); // drew X=1 card (lost HP)
        Assert.Contains("翻面", state.Player(1).Flags);
    }

    [Fact]
    public async Task Duanliang_converts_a_black_basic_card_to_bingliang()
    {
        var used = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["xuhuang", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request => request is PlayPhaseRequest play
                    ? (used || !play.Options.Any(option =>
                            option.Variant == "duanliang" &&
                            option.CardId == 1 &&
                            option.TargetIds.SequenceEqual(new[] { 1 }))
                        ? EndPhase(play)
                        : UseOption(play, "duanliang", 1, 1, ref used))
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}")));
        var state = fixture.Engine.State;
        Assert.Contains("断粮", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(used);
        Assert.Equal(new[] { 1 }, state.Player(1).JudgmentArea.ToArray());
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.DoesNotContain(1, state.Player(0).Hand);
    }

    [Theory]
    [InlineData("menghuo")]
    [InlineData("zhurong")]
    public async Task Nanman_immune_owner_gains_the_card_after_another_players_nanman_resolves(string generalId)
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["nanman", "shan", "shan", "shan"]),
            [generalId, "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i != 1)
                {
                    return new PickFirstAgent();
                }

                return new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                        {
                            var option = play.Options.FirstOrDefault(candidate =>
                                candidate.Kind == PlayOptionKind.UseCard && candidate.CardId == 5);
                            return option is not null ? PlayerDecision.Option(option.Id) : EndPhase(play);
                        }
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                });
            });
        var state = fixture.Engine.State;
        state.CurrentPlayerId = 1;
        Assert.True(state.Player(0).Skills.Contains("祸首") || state.Player(0).Skills.Contains("巨象"));

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Contains(5, state.Player(0).Hand);
        Assert.Equal(5, state.Player(0).Hp); // 南蛮入侵 was ineffective against the owner
        Assert.Equal(3, state.Player(2).Hp); // other characters took 1 damage
    }

    [Fact]
    public async Task Zaiqi_reveals_cards_instead_of_drawing_and_heals_for_hearts()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["menghuo", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("再起"):
                            return PlayerDecision.Option("yes");
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(0).Hp = 3; // lost 2 HP -> X=2: id21 spade black, id22 heart red
        Assert.Contains("再起", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(0).Hp); // one heart healed 1
        Assert.Equal(4, state.Player(0).Hand.Count); // no normal draw
        Assert.Contains(21, state.DiscardPile);
        Assert.Contains(22, state.DiscardPile);
        Assert.Equal(23, state.DrawPile[0]); // top two consumed by 再起, then no normal draw
    }

    [Fact]
    public async Task Lieren_pindian_win_after_slash_damage_obtains_a_card_from_target()
    {
        var top = new List<string>
        {
            "sha", "shan", "shan", "shan", // P0 祝融
            "tao", "tao", "tao", "tao",     // P1 (no 闪)
            "tao", "tao", "tao", "tao",     // P2
            "tao", "tao", "tao", "tao",     // P3
            "tao", "tao", "tao", "tao",     // P4
            "tao", "tao",
        };
        var fixture = NewScenario(
            top,
            ["zhurong", "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    var usedSha = false;
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case PlayPhaseRequest play:
                                if (!usedSha)
                                {
                                    var option = play.Options.FirstOrDefault(candidate =>
                                        candidate.Kind == PlayOptionKind.UseCard &&
                                        candidate.CardId == 1 &&
                                        candidate.TargetIds.SequenceEqual(new[] { 1 }));
                                    if (option is not null)
                                    {
                                        usedSha = true;
                                        return PlayerDecision.Option(option.Id);
                                    }
                                }

                                return EndPhase(play);
                            case ChooseOptionRequest option when option.Prompt.Contains("烈刃"):
                                return PlayerDecision.Option("yes");
                            case ChooseCardsRequest choose when choose.Prompt.Contains("拼点"):
                                return PlayerDecision.Cards(22); // draw-phase tao rank 9
                            case ChooseTargetCardRequest target:
                                return PlayerDecision.Option(target.Options[0].Id);
                            default:
                                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                        }
                    });
                }

                if (i == 1)
                {
                    return new RespondAgent(request => request is ChooseCardsRequest choose && choose.Prompt.Contains("拼点")
                        ? PlayerDecision.Cards(5)
                        : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        Assert.Contains("烈刃", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(2, state.Player(1).Hand.Count);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Contains(6, state.Player(0).Hand); // target's hand:0 after the pindian card (5) was discarded
        Assert.Contains(5, state.DiscardPile);
        Assert.Contains(22, state.DiscardPile);
    }

    [Fact]
    public async Task Yinghun_makes_a_chosen_character_draw_and_discard_lost_hp_cards()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["sunjian", "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case ChooseOptionRequest option when option.Prompt.Contains("英魂：选择一名其他角色"):
                                return PlayerDecision.Option("target:1");
                            case ChooseOptionRequest option when option.Prompt.Contains("英魂：请选择效果"):
                                return PlayerDecision.Option("drawdiscard");
                            case PlayPhaseRequest play:
                                return EndPhase(play);
                            case ChooseCardsRequest choose:
                                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                            default:
                                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                        }
                    });
                }

                if (i == 1)
                {
                    return new RespondAgent(request => request is ChooseCardsRequest choose && choose.Prompt.Contains("英魂")
                        ? PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray())
                        : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        state.Player(0).Hp = 3; // lost 2
        Assert.Contains("英魂", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(1).Hand.Count); // 4 + 2 - 2
        var request = Assert.Single(fixture.Agents[1] is RespondAgent response
            ? response.Requests.OfType<ChooseCardsRequest>()
            : throw new InvalidOperationException());
        Assert.Equal(2, request.MinCount);
        Assert.Contains("英魂", request.Prompt);
        Assert.Contains(state.Log, line => line.Contains("[英魂]"));
    }

    [Fact]
    public async Task Haoshi_draws_two_extra_and_gives_half_hand_when_above_five()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["lusu", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("好施"):
                            return PlayerDecision.Option("yes");
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseCardsRequest choose when choose.Prompt.Contains("好施"):
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("好施", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        // 4 hand + 4 drawn = 8; gives 4 to the other player (all had 4, first by seat).
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Equal(8, state.Player(1).Hand.Count);
        Assert.Equal(4, state.Player(0).Hp);
    }

    [Fact]
    public async Task Dimeng_discards_the_hand_difference_and_swaps_hands()
    {
        var top = TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]);
        var used = false;
        var fixture = NewScenario(
            top,
            ["lusu", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("好施"):
                            return PlayerDecision.Option("no");
                        case PlayPhaseRequest play:
                            if (!used)
                            {
                                used = true;
                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.SkillId == "缔盟").Id);
                            }

                            return EndPhase(play);
                        case ChooseOptionRequest option when option.Prompt.Contains("缔盟：选择第一名"):
                            return PlayerDecision.Option("target:1");
                        case ChooseOptionRequest option when option.Prompt.Contains("缔盟：选择第二名"):
                            return PlayerDecision.Option("target:2");
                        case ChooseCardsRequest choose when choose.Prompt.Contains("缔盟"):
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(2).Hand.RemoveRange(2, 2); // P2 has 2 cards, P1 has 4 -> cost 2
        Assert.Contains("缔盟", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(2, state.Player(1).Hand.Count);
        Assert.Equal(4, state.Player(2).Hand.Count);
        Assert.Equal(4, state.Player(0).Hand.Count); // 6 - 2 cost
        Assert.Contains("缔盟", state.Player(0).UsedSkillsThisTurn);
    }

    [Fact]
    public async Task Jiuchi_uses_a_spade_card_as_jiu()
    {
        var used = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["dongzhuo", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            if (!used)
                            {
                                var option = play.Options.FirstOrDefault(candidate =>
                                    candidate.Variant == "jiuchi" && candidate.CardId == 1);
                                if (option is not null)
                                {
                                    used = true;
                                    return PlayerDecision.Option(option.Id);
                                }
                            }

                            return EndPhase(play);
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("酒池", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(used);
        Assert.True(state.Player(0).UsedJiuThisTurn);
        Assert.Equal(1, state.Player(0).SlashDamageBonus);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.Equal(8, state.Player(0).Hp); // 董卓 as lord starts at 9, 崩坏 loses 1 at finish
    }

    [Fact]
    public async Task Mengjin_requires_two_jinks_for_a_female_target()
    {
        var fixture = NewScenario(
            TopFor(["sha", "shan", "shan", "shan"], ["shan", "shan", "tao", "tao"]),
            ["dongzhuo", "sunshangxiang", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    var used = false;
                    return new RespondAgent(request => request is PlayPhaseRequest play
                        ? (used || !play.Options.Any(option =>
                                option.Kind == PlayOptionKind.UseCard &&
                                option.CardId == 1 &&
                                option.TargetIds.SequenceEqual(new[] { 1 }))
                            ? EndPhase(play)
                            : UseCard(play, 1, 1, ref used))
                        : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
                }

                if (i == 1)
                {
                    return new RespondAgent(request => request is ChooseCardsRequest choose && choose.Prompt.Contains("闪")
                        ? PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray())
                        : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        Assert.Contains("肉林", state.Player(0).Skills);
        var agent1 = Assert.IsType<RespondAgent>(fixture.Agents[1]);

        await fixture.Engine.PlayTurnAsync();

        var request = Assert.Single(agent1.Requests.OfType<ChooseCardsRequest>());
        Assert.Equal(2, request.MinCount);
        Assert.Equal(2, request.MaxCount);
        Assert.Equal(2, state.Player(1).Hand.Count); // both 闪 were needed
        Assert.Equal(3, state.Player(1).Hp);
    }

    [Fact]
    public async Task Baonue_lord_judges_and_heals_on_spade_after_other_qun_deals_damage()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["dongzhuo", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request => request is ChooseOptionRequest option && option.Prompt.Contains("暴虐")
                    ? PlayerDecision.Option("yes")
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}")));
        var state = fixture.Engine.State;
        state.Player(0).Hp = 7;
        Assert.Contains("暴虐", state.Player(0).Skills);

        await fixture.Engine.DealDamageAsync(4, 1, 1); // 貂蝉 (Qun) damages 孙权

        Assert.Equal(8, state.Player(0).Hp); // judgment id21 is spade -> +1 HP
        Assert.Equal(3, state.Player(1).Hp);
        Assert.Contains(21, state.DiscardPile);
        Assert.Contains(state.Log, line => line.Contains("[暴虐]"));
    }

    [Fact]
    public async Task Wansha_prevents_non_dying_characters_from_using_peach_on_jiaxu_turn()
    {
        var top = new List<string>
        {
            "shan", "shan", "shan", "shan", // P0 贾诩
            "shan", "shan", "shan", "shan", // P1 孙权 (dying)
            "tao", "shan", "shan", "shan",  // P2 刘备 has a 桃
            "shan", "shan", "shan", "shan", // P3
            "shan", "shan", "shan", "shan", // P4
        };
        var fixture = NewScenario(
            top,
            ["jiaxu", "sunquan", "liubei", "caocao", "diaochan"]);
        var state = fixture.Engine.State;
        state.Player(1).Hp = 1;
        Assert.Contains("完杀", state.Player(0).Skills);

        await fixture.Engine.DealDamageAsync(0, 1, 1);

        Assert.False(state.Player(1).Alive);
        Assert.Contains(9, state.Player(2).Hand); // 刘备's 桃 was not used during 贾诩's turn
        Assert.True(state.Player(0).Alive);
    }

    [Fact]
    public void Feiying_adds_one_to_distance_when_others_target_shencaocao()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["sunquan", "shencaocao", "liubei", "caocao", "diaochan"]);
        var state = fixture.Engine.State;
        Assert.Contains("飞影", state.Player(1).Skills);
        Assert.Equal(2, DistanceCalculator.Distance(state, 0, 1)); // seat distance 1 + 飞影
        Assert.Equal(1, DistanceCalculator.Distance(state, 1, 0)); // 神曹操 attacking others is not affected
        Assert.Equal(1, DistanceCalculator.Distance(state, 0, 4));
    }

    [Fact]
    public async Task Kuangbao_starts_with_two_marks_and_gains_one_for_dealing_and_taking_damage()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["shenlvbu", "sunquan", "liubei", "caocao", "diaochan"]);
        var state = fixture.Engine.State;
        Assert.Equal(2, state.Player(0).RageMarks);
        Assert.Contains("狂暴", state.Player(0).Skills);

        await fixture.Engine.DealDamageAsync(0, 1, 1); // 神吕布 deals 1
        Assert.Equal(3, state.Player(0).RageMarks);
        await fixture.Engine.DealDamageAsync(2, 0, 1); // 神吕布 takes 1
        Assert.Equal(4, state.Player(0).RageMarks);
    }

    private static PlayerDecision UseOption(
        PlayPhaseRequest play,
        string variant,
        int cardId,
        int targetId,
        ref bool used)
    {
        var option = play.Options.Single(candidate =>
            candidate.Variant == variant &&
            candidate.CardId == cardId &&
            candidate.TargetIds.SequenceEqual(new[] { targetId }));
        used = true;
        return PlayerDecision.Option(option.Id);
    }

    private static PlayerDecision UseCard(
        PlayPhaseRequest play,
        int cardId,
        int targetId,
        ref bool used)
    {
        var option = play.Options.Single(candidate =>
            candidate.Kind == PlayOptionKind.UseCard &&
            candidate.CardId == cardId &&
            candidate.TargetIds.SequenceEqual(new[] { targetId }));
        used = true;
        return PlayerDecision.Option(option.Id);
    }
}
