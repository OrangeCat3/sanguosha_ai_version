using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class MoreStandardSkillTests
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
    public async Task Jiuyuan_heals_lord_sunquan_one_extra_when_a_wu_character_saves_him()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["tao", "shan", "shan", "shan"]),
            ["sunquan", "zhouyu", "liubei", "caocao", "diaochan"]);
        var state = fixture.Engine.State;
        Assert.Contains("救援", state.Player(0).Skills);
        state.Player(0).Hp = 1;

        await fixture.Engine.DealDamageAsync(2, 0, 1);

        Assert.True(state.Player(0).Alive);
        Assert.Equal(2, state.Player(0).Hp); // 1 from 桃 + 1 from 救援
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.Contains(5, state.DiscardPile);
    }

    [Fact]
    public async Task Guicai_replaces_a_spade_judgment_with_a_heart_card_from_hand()
    {
        var top = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            top.Add("shan");
        }

        top.Add("sha");  // id 21: spade judgment
        top.Add("tao");  // id 22: draw
        top.Add("tao");  // id 23: draw
        top.Add("lebu"); // id 24: delayed trick placed on P0
        var playPhaseSeen = false;
        var fixture = NewScenario(
            top,
            ["simayi", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("鬼才"):
                            return PlayerDecision.Option("yes");
                        case ChooseCardsRequest choose when choose.Prompt.Contains("鬼才"):
                            return PlayerDecision.Cards(2); // heart 闪 in the initial hand
                        case PlayPhaseRequest play:
                            playPhaseSeen = true;
                            return PlayerDecision.Option(
                                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.DrawPile.Remove(24);
        state.Player(0).JudgmentArea.Add(24);
        Assert.Contains("鬼才", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(playPhaseSeen); // 乐不思蜀被改判为红桃，出牌阶段没有被跳过
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.DoesNotContain(2, state.Player(0).Hand);
        Assert.Contains(2, state.DiscardPile);
        Assert.Contains(21, state.DiscardPile);
        Assert.Contains(24, state.DiscardPile);
        Assert.Empty(state.Player(0).JudgmentArea);
    }

    [Fact]
    public async Task Guanxing_arranges_viewed_cards_on_top_and_bottom()
    {
        var top = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            top.Add("shan");
        }

        top.AddRange(["sha", "tao", "shan", "juedou", "wuzhong", "tao", "tao"]); // ids 21..27
        var guanxingPrompts = 0;
        var fixture = NewScenario(
            top,
            ["zhugeliang", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("观星"):
                            guanxingPrompts++;
                            return PlayerDecision.Option(guanxingPrompts == 1 ? "guanxing:24" : "done");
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
        Assert.Contains("观星", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(2, guanxingPrompts);
        Assert.Contains(24, state.Player(0).Hand); // chosen for the top
        Assert.Contains(26, state.Player(0).Hand); // next card from the draw pile
        Assert.DoesNotContain(21, state.Player(0).Hand);
        Assert.DoesNotContain(22, state.Player(0).Hand);
        Assert.Equal(new[] { 21, 22, 23, 25 }, state.DrawPile.TakeLast(4).ToArray());
        Assert.Equal(4, state.Player(0).Hand.Count);
    }

    [Fact]
    public async Task Rende_gives_cards_heals_on_first_two_and_can_be_used_repeatedly()
    {
        var gaveOnce = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["liubei", "sunquan", "caocao", "guanyu", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            if (!gaveOnce)
                            {
                                gaveOnce = true;
                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.SkillId == "仁德").Id);
                            }

                            return PlayerDecision.Option(
                                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseOptionRequest option when option.Prompt.Contains("仁德"):
                            return PlayerDecision.Option("target:1");
                        case ChooseCardsRequest choose when choose.Prompt.Contains("仁德"):
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(2).ToArray());
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(0).Hp = 3;
        Assert.Contains("仁德", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(0).Hp); // 3 + 1 from 仁德
        Assert.Equal(6, state.Player(1).Hand.Count);
        Assert.Contains(1, state.Player(1).Hand);
        Assert.Contains(2, state.Player(1).Hand);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Equal(2, state.Player(0).RendeGivenThisTurn);
    }

    [Fact]
    public async Task Fanjian_target_guesses_suit_then_gets_a_card_and_may_take_damage()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"], extraDrawCards: 3),
            ["zhouyu", "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    var used = false;
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case PlayPhaseRequest play:
                                if (!used)
                                {
                                    used = true;
                                    return PlayerDecision.Option(
                                        play.Options.Single(option => option.SkillId == "反间").Id);
                                }

                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                            case ChooseOptionRequest option when option.Prompt.Contains("反间：选择一名其他角色"):
                                return PlayerDecision.Option("target:1");
                            case ChooseCardsRequest choose when choose.Prompt.Contains("反间"):
                                return PlayerDecision.Cards(1); // spade
                            case ChooseCardsRequest choose:
                                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                            default:
                                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                        }
                    });
                }

                if (i == 1)
                {
                    return new RespondAgent(request =>
                    {
                        if (request is ChooseOptionRequest option && option.Prompt.Contains("反间"))
                        {
                            return PlayerDecision.Option("suit:Heart");
                        }

                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    });
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        Assert.Contains("反间", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(5, state.Player(1).Hand.Count);
        Assert.Contains(1, state.Player(1).Hand);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Contains("反间", state.Player(0).UsedSkillsThisTurn);
        Assert.DoesNotContain(1, state.Player(0).Hand);
    }

    [Fact]
    public async Task Lijian_discards_a_card_to_make_two_male_players_duel()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["diaochan", "sunquan", "liubei", "caocao", "guanyu"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            if (play.Options.Any(option => option.SkillId == "离间"))
                            {
                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.SkillId == "离间").Id);
                            }

                            return PlayerDecision.Option(
                                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseOptionRequest option when option.Prompt.Contains("选择视为使用【决斗】"):
                            return PlayerDecision.Option("user:1");
                        case ChooseOptionRequest option when option.Prompt.Contains("选择【决斗】的目标"):
                            return PlayerDecision.Option("target:2");
                        case ChooseOptionRequest option when option.Prompt.Contains("闭月"):
                            return PlayerDecision.Option("no");
                        case ChooseCardsRequest choose when choose.Prompt.Contains("离间"):
                            return PlayerDecision.Cards(1);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("离间", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(2).Hp); // 刘备 failed to answer 孙权's duel and took 1 damage
        Assert.Equal(4, state.Player(1).Hp);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Contains("离间", state.Player(0).UsedSkillsThisTurn);
        Assert.Contains(1, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Tieji_red_judgment_prevents_the_target_from_using_jink()
    {
        var fixture = NewScenario(
            TopFor(["sha", "shan", "shan", "shan"], ["shan", "shan", "tao", "tao"]),
            ["machao", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("铁骑"):
                            return PlayerDecision.Option("yes");
                        case PlayPhaseRequest play:
                        {
                            var option = play.Options.FirstOrDefault(candidate =>
                                candidate.Kind == PlayOptionKind.UseCard && candidate.CardId == 1);
                            return option is not null
                                ? PlayerDecision.Option(option.Id)
                                : PlayerDecision.Option(play.Options.Single(x => x.Kind == PlayOptionKind.EndPhase).Id);
                        }
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        var redCardId = state.DrawPile.First(id => state.Card(id).Color == CardColor.Red);
        state.DrawPile.Remove(redCardId);
        state.DrawPile.Insert(2, redCardId); // becomes the judgment card after the two draw-phase cards
        Assert.Contains("铁骑", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(4, state.Player(1).Hand.Count); // two 闪 stayed in hand, unused
        Assert.Contains(redCardId, state.DiscardPile);
        Assert.Contains(1, state.DiscardPile);
    }

    [Fact]
    public async Task Liuli_discards_a_card_and_redirects_slash_to_another_target_in_range()
    {
        var top = new List<string>
        {
            "sha", "shan", "shan", "shan", // P0
            "shan", "shan", "tao", "tao",   // P1 大乔
            "tao", "tao", "tao", "tao",     // P2
            "tao", "tao", "tao", "tao",     // P3
            "tao", "tao", "tao", "tao",     // P4
            "tao", "tao",
        };
        var fixture = NewScenario(
            top,
            ["sunquan", "daqiao", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return new RespondAgent(request => request is PlayPhaseRequest play
                        ? PlayerDecision.Option(
                            play.Options.FirstOrDefault(option =>
                                option.Kind == PlayOptionKind.UseCard &&
                                option.CardId == 1 &&
                                option.TargetIds.SequenceEqual(new[] { 1 }))?.Id
                            ?? play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id)
                        : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
                }

                if (i == 1)
                {
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case ChooseOptionRequest option when option.Prompt.Contains("选择转移给"):
                                return PlayerDecision.Option("target:2");
                            case ChooseOptionRequest option when option.Prompt.Contains("流离"):
                                return PlayerDecision.Option("yes");
                            case ChooseCardsRequest choose when choose.Prompt.Contains("流离"):
                                return PlayerDecision.Cards(5);
                            default:
                                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                        }
                    });
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        Assert.Contains("流离", state.Player(1).Skills);
        Assert.Equal(3, state.Player(1).Hp);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.Equal(3, state.Player(2).Hp); // 刘备 became the new target and had no 闪
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(5, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Hujia_asks_other_wei_players_to_play_jink_for_lord_caocao()
    {
        var top = new List<string>
        {
            "tao", "tao", "tao", "tao",     // P0 曹操
            "sha", "shan", "tao", "tao",    // P1 孙权 (attacker)
            "shan", "shan", "tao", "tao",   // P2 张辽 (Wei helper with 闪)
            "tao", "tao", "tao", "tao",     // P3 夏侯惇 (Wei, no 闪)
            "tao", "tao", "tao", "tao",     // P4 貂蝉
            "tao", "tao",
        };
        var helperPromptCount = 0;
        var fixture = NewScenario(
            top,
            ["caocao", "sunquan", "zhangliao", "xiahoudun", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case ChooseOptionRequest option when option.Prompt.Contains("护驾"):
                                return PlayerDecision.Option("yes");
                            case PlayPhaseRequest play:
                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                            case ChooseCardsRequest choose:
                                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                            default:
                                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                        }
                    });
                }

                if (i == 1)
                {
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case PlayPhaseRequest play:
                            {
                                var option = play.Options.FirstOrDefault(candidate =>
                                    candidate.Kind == PlayOptionKind.UseCard &&
                                    candidate.CardId == 5 &&
                                    candidate.TargetIds.SequenceEqual(new[] { 0 }));
                                return option is not null
                                    ? PlayerDecision.Option(option.Id)
                                    : PlayerDecision.Option(play.Options.Single(x => x.Kind == PlayOptionKind.EndPhase).Id);
                            }
                            case ChooseCardsRequest choose:
                                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                            default:
                                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                        }
                    });
                }

                if (i == 2)
                {
                    return new RespondAgent(request =>
                    {
                        if (request is ChooseCardsRequest choose && choose.Prompt.Contains("护驾"))
                        {
                            helperPromptCount++;
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        }

                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    });
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        Assert.Contains("护驾", state.Player(0).Skills);
        Assert.True(state.Player(0).IsLord);

        await fixture.Engine.PlayTurnAsync(); // P0 曹操's turn: draw then end
        await fixture.Engine.PlayTurnAsync(); // P1 孙权 attacks lord 曹操

        Assert.Equal(1, helperPromptCount);
        Assert.Equal(5, state.Player(0).Hp);
        Assert.Equal(3, state.Player(2).Hand.Count);
        Assert.Contains(5, state.DiscardPile);
        Assert.Contains(9, state.DiscardPile); // 张辽's 闪 used for 护驾
    }

    [Fact]
    public async Task Jijiang_lets_another_shu_player_supply_a_slash_for_lord_liubei()
    {
        var top = new List<string>
        {
            "tao", "tao", "tao", "tao",     // P0 刘备
            "tao", "tao", "tao", "tao",     // P1 孙权 (target)
            "sha", "shan", "shan", "shan",  // P2 关羽 (Shu helper)
            "tao", "tao", "tao", "tao",     // P3 曹操
            "tao", "tao", "tao", "tao",     // P4 貂蝉
            "tao", "tao",
        };
        var helperCardId = 0;
        var fixture = NewScenario(
            top,
            ["liubei", "sunquan", "guanyu", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    var used = false;
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case PlayPhaseRequest play:
                                if (!used)
                                {
                                    var option = play.Options.FirstOrDefault(candidate =>
                                        candidate.SkillId == "激将" &&
                                        candidate.TargetIds.SequenceEqual(new[] { 1 }));
                                    if (option is not null)
                                    {
                                        used = true;
                                        return PlayerDecision.Option(option.Id);
                                    }
                                }

                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                            case ChooseCardsRequest choose:
                                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                            case ChooseOptionRequest option:
                                return PlayerDecision.Cancel();
                            default:
                                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                        }
                    });
                }

                if (i == 2)
                {
                    return new RespondAgent(request =>
                    {
                        if (request is ChooseCardsRequest choose && choose.Prompt.Contains("激将"))
                        {
                            helperCardId = choose.CandidateCardIds[0];
                            return PlayerDecision.Cards(helperCardId);
                        }

                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    });
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        Assert.Contains("激将", state.Player(0).Skills);
        Assert.True(state.Player(0).IsLord);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(9, helperCardId);
        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(3, state.Player(2).Hand.Count);
        Assert.DoesNotContain(9, state.Player(2).Hand);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Equal(5, state.Player(0).Hp);
        Assert.Contains(9, state.DiscardPile);
    }

    [Fact]
    public async Task Lianying_draws_a_card_when_luxun_loses_his_last_hand_card()
    {
        var fixture = NewScenario(
            TopFor(["sha", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            ["luxun", "sunquan", "liubei", "caocao", "diaochan"]);
        var state = fixture.Engine.State;
        Assert.Contains("连营", state.Player(0).Skills);
        // 陆逊 loses his only hand card through the shared removal path.
        state.Player(0).Hand.Clear();
        state.Player(0).Hand.Add(1);

        fixture.Engine.DiscardFromHand(0, 1);

        Assert.Equal(new[] { 21 }, state.Player(0).Hand.ToArray());
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(state.Log, line => line.Contains("连营"));
    }
}
