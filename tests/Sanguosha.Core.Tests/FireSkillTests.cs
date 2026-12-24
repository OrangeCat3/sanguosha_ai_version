using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class FireSkillTests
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
    public async Task Qiangxi_loses_hp_and_deals_one_damage_in_range()
    {
        var used = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["dianwei", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            if (!used)
                            {
                                used = true;
                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.SkillId == "强袭").Id);
                            }

                            return EndPhase(play);
                        case ChooseOptionRequest option when option.Prompt.Contains("强袭：选择攻击范围内"):
                            return PlayerDecision.Option("target:1");
                        case ChooseOptionRequest option when option.Prompt.Contains("强袭：请选择发动代价"):
                            return PlayerDecision.Option("losehp");
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("强袭", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(0).Hp);
        Assert.Equal(3, state.Player(1).Hp);
        Assert.Contains("强袭", state.Player(0).UsedSkillsThisTurn);
    }

    [Fact]
    public async Task Quhu_pindian_win_lets_target_damage_a_chosen_player()
    {
        var used = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["xunyu", "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case PlayPhaseRequest play:
                                if (!used)
                                {
                                    used = true;
                                    return PlayerDecision.Option(
                                        play.Options.Single(option => option.SkillId == "驱虎").Id);
                                }

                                return EndPhase(play);
                            case ChooseOptionRequest option when option.Prompt.Contains("驱虎：选择一名体力值大于你的角色"):
                                return PlayerDecision.Option("target:1");
                            case ChooseCardsRequest choose when choose.Prompt.Contains("拼点"):
                                return PlayerDecision.Cards(22); // rank 9 (ids 21,22 are drawn tao)
                            case ChooseOptionRequest option when option.Prompt.Contains("驱虎：你赢了拼点"):
                                return PlayerDecision.Option("target:2");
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
                        request is ChooseCardsRequest choose && choose.Prompt.Contains("拼点")
                            ? PlayerDecision.Cards(5) // rank 5
                            : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        state.Player(0).Hp = 3; // target 孙权 has 4 HP > 3
        Assert.Contains("驱虎", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(0).Hp);
        Assert.Equal(3, state.Player(1).Hand.Count); // used 1 card for pindian
        Assert.Equal(3, state.Player(2).Hp); // 刘备 took damage from 孙权 via 驱虎
        Assert.Contains("驱虎", state.Player(0).UsedSkillsThisTurn);
        Assert.Contains(5, state.DiscardPile);
        Assert.Contains(22, state.DiscardPile);
    }

    [Fact]
    public async Task Jieming_refills_a_chosen_players_hand_up_to_max_hp()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["xunyu", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("节命") &&
                                                              option.Prompt.Contains("是否"):
                            return PlayerDecision.Option("yes");
                        case ChooseOptionRequest option when option.Prompt.Contains("节命：选择一名角色"):
                            return PlayerDecision.Option("target:1");
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(1).Hand.RemoveRange(2, 2); // P1 has 2 cards, max HP 4
        Assert.Contains("节命", state.Player(0).Skills);

        await fixture.Engine.DealDamageAsync(2, 0, 1);

        Assert.Equal(3, state.Player(0).Hp);
        Assert.Equal(4, state.Player(1).Hand.Count);
        Assert.Contains(21, state.Player(1).Hand);
        Assert.Contains(22, state.Player(1).Hand);
        Assert.Contains(state.Log, line => line.Contains("节命"));
    }

    [Fact]
    public async Task Lianhuan_uses_a_club_card_as_tiesuo()
    {
        var used = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["pangtong", "sunquan", "liubei", "caocao", "diaochan"],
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
                                    candidate.Variant == "lianhuan" &&
                                    candidate.CardId == 3 &&
                                    candidate.TargetIds.SequenceEqual(new[] { 1 }));
                                if (option is not null)
                                {
                                    used = true;
                                    return PlayerDecision.Option(option.Id);
                                }
                            }

                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("连环", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(used);
        Assert.True(state.Player(1).IsChained);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Contains(3, state.DiscardPile);
    }

    [Fact]
    public async Task Niepan_discards_zones_heals_to_three_and_draws_three_once()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["pangtong", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request => request is ChooseOptionRequest option && option.Prompt.Contains("涅槃")
                    ? PlayerDecision.Option("yes")
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}")));
        var state = fixture.Engine.State;
        state.Player(0).Hp = 1;
        Assert.Contains("涅槃", state.Player(0).Skills);

        await fixture.Engine.DealDamageAsync(2, 0, 1);

        Assert.True(state.Player(0).Alive);
        Assert.Equal(3, state.Player(0).Hp);
        Assert.Equal(3, state.Player(0).Hand.Count);
        Assert.Contains("涅槃已用", state.Player(0).Flags);
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(21, state.Player(0).Hand);
    }

    [Fact]
    public async Task Bazhen_gives_wolong_a_virtual_bagua_when_his_armor_slot_is_empty()
    {
        var top = new List<string>
        {
            "tao", "tao", "tao", "tao",       // P0 卧龙 (no 闪)
            "sha", "tao", "tao", "tao",       // P1 孙权
            "tao", "tao", "tao", "tao",       // P2
            "tao", "tao", "tao", "tao",       // P3
            "tao", "tao", "tao", "tao",       // P4
            "tao", "tao",
        };
        var baguaAsked = false;
        var fixture = NewScenario(
            top,
            ["wolongzhugeliang", "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return new RespondAgent(request =>
                    {
                        if (request is ChooseOptionRequest option && option.Prompt.Contains("八卦阵"))
                        {
                            baguaAsked = true;
                            return PlayerDecision.Option("yes");
                        }

                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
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
                                    : EndPhase(play);
                            }
                            case ChooseCardsRequest choose:
                                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                            default:
                                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                        }
                    });
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        var redCardId = state.DrawPile.Skip(2).First(id => state.Card(id).Color == CardColor.Red);
        state.DrawPile.Remove(redCardId);
        state.DrawPile.Insert(2, redCardId); // judgment card after P1's two draw-phase cards
        state.CurrentPlayerId = 1;
        Assert.Contains("八阵", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(baguaAsked);
        Assert.Equal(4, state.Player(0).Hp); // bagua judged red -> dodge
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.False(state.Player(0).Equipment.ContainsKey(EquipSlot.Armor));
    }

    [Fact]
    public async Task Huoji_uses_a_red_card_as_huogong_and_discards_a_matching_suit()
    {
        var used = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["wolongzhugeliang", "sunquan", "liubei", "caocao", "diaochan"],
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
                                    candidate.Variant == "huoji" &&
                                    candidate.CardId == 2 &&
                                    candidate.TargetIds.SequenceEqual(new[] { 1 }));
                                if (option is not null)
                                {
                                    used = true;
                                    return PlayerDecision.Option(option.Id);
                                }
                            }

                            return EndPhase(play);
                        case ChooseCardsRequest choose when choose.Prompt.Contains("无懈可击"):
                            return PlayerDecision.Cancel();
                        case ChooseCardsRequest choose when choose.Prompt.Contains("火攻"):
                            return PlayerDecision.Cards(1); // spade, matching P1's revealed first spade 闪
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("火计", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(used);
        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Equal(4, state.Player(1).Hand.Count); // revealed card is not removed
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(2, state.DiscardPile);
    }

    [Fact]
    public async Task Kanpo_uses_a_black_hand_card_as_Wuxie_to_nullify_a_trick()
    {
        var p0WuxieResponses = 0;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["wuzhong", "shan", "shan", "shan"]),
            ["wolongzhugeliang", "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return new RespondAgent(request =>
                    {
                        if (request is ChooseCardsRequest choose && choose.Prompt.Contains("无懈可击"))
                        {
                            p0WuxieResponses++;
                            return p0WuxieResponses == 1
                                ? PlayerDecision.Cards(choose.CandidateCardIds[0]) // spade 闪 via 看破
                                : PlayerDecision.Cancel();
                        }

                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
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
                                    candidate.Kind == PlayOptionKind.UseCard && candidate.CardId == 5);
                                return option is not null
                                    ? PlayerDecision.Option(option.Id)
                                    : EndPhase(play);
                            }
                            case ChooseCardsRequest choose:
                                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                            default:
                                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                        }
                    });
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        state.CurrentPlayerId = 1;
        Assert.Contains("看破", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(p0WuxieResponses >= 1);
        Assert.Equal(3, state.Player(0).Hand.Count);
        Assert.DoesNotContain(1, state.Player(0).Hand);
        Assert.DoesNotContain(23, state.Player(1).Hand); // 无中生有 was nullified, so no extra draws
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(5, state.DiscardPile);
        Assert.Contains(state.Log, line => line.Contains("nullified"));
    }

    [Fact]
    public async Task Tianyi_pindian_win_unlocks_an_extra_unlimited_range_slash()
    {
        var top = new List<string>
        {
            "sha", "shan", "shan", "shan",       // P0 太史慈
            "shan", "shan", "shan", "shan",      // P1
            "tao", "tao", "tao", "tao",          // P2
            "tao", "tao", "tao", "tao",          // P3
            "tao", "tao", "tao", "tao",          // P4
            "tao", "tao",
        };
        var fixture = NewScenario(
            top,
            ["taishici", "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    var usedTianyi = false;
                    var usedSha = false;
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case PlayPhaseRequest play:
                                if (!usedTianyi)
                                {
                                    usedTianyi = true;
                                    return PlayerDecision.Option(
                                        play.Options.Single(option => option.SkillId == "天义").Id);
                                }

                                if (!usedSha)
                                {
                                    var option = play.Options.FirstOrDefault(candidate =>
                                        candidate.Kind == PlayOptionKind.UseCard &&
                                        candidate.CardId == 1 &&
                                        candidate.TargetIds.SequenceEqual(new[] { 2 }));
                                    if (option is not null)
                                    {
                                        usedSha = true;
                                        return PlayerDecision.Option(option.Id);
                                    }
                                }

                                return EndPhase(play);
                            case ChooseOptionRequest option when option.Prompt.Contains("天义：选择一名角色进行拼点"):
                                return PlayerDecision.Option("target:1");
                            case ChooseCardsRequest choose when choose.Prompt.Contains("拼点"):
                                return PlayerDecision.Cards(22); // rank 9, beats P1's rank 5
                            default:
                                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                        }
                    });
                }

                if (i == 1)
                {
                    return new RespondAgent(request =>
                        request is ChooseCardsRequest choose && choose.Prompt.Contains("拼点")
                            ? PlayerDecision.Cards(5)
                            : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        Assert.Contains("天义", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(2).Hp); // seat 2 is distance 2, hit thanks to 天义胜
        Assert.Equal(5, state.Player(0).Hp);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.DoesNotContain("天义胜", state.Player(0).Flags);
        Assert.Contains("天义", state.Player(0).UsedSkillsThisTurn);
    }

    [Fact]
    public async Task Luanji_uses_two_same_suit_cards_as_wanjian()
    {
        var top = new List<string>
        {
            "shan", "shan", "shan", "shan",   // P0 袁绍
            "tao", "tao", "tao", "tao",       // P1
            "tao", "tao", "tao", "tao",       // P2
            "tao", "tao", "tao", "tao",       // P3
            "tao", "tao", "tao", "tao",       // P4
            "tao", "tao",
        };
        var used = false;
        var fixture = NewScenario(
            top,
            ["yuanshao", "sunquan", "liubei", "caocao", "diaochan"],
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
                                    candidate.Variant == "luanji" &&
                                    candidate.CardId == 1 &&
                                    candidate.ExtraCardIds.Contains(21));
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
        Assert.Contains("乱击", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(used);
        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(3, state.Player(2).Hp);
        Assert.Equal(3, state.Player(3).Hp);
        Assert.Equal(2, state.Player(4).Hp);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(21, state.DiscardPile);
    }

    [Fact]
    public async Task Xueyi_raises_hand_limit_by_two_per_other_qun_player()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["yuanshao", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request => request is PlayPhaseRequest play
                    ? EndPhase(play)
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}")));
        var state = fixture.Engine.State;
        Assert.Contains("血裔", state.Player(0).Skills);
        Assert.True(state.Player(0).IsLord);

        await fixture.Engine.PlayTurnAsync();

        // P0 has 6 hand cards, 5 HP and one other Qun character (貂蝉): limit 5+2=7 -> discard nothing.
        Assert.Equal(6, state.Player(0).Hand.Count);
    }

    [Fact]
    public async Task Shuangxiong_judges_obtains_card_and_uses_opposite_color_as_juedou()
    {
        var used = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["yanliangwenchou", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("双雄"):
                            return PlayerDecision.Option("yes");
                        case PlayPhaseRequest play:
                            if (!used)
                            {
                                var option = play.Options.FirstOrDefault(candidate =>
                                    candidate.Variant == "shuangxiong" &&
                                    candidate.CardId == 2 &&
                                    candidate.TargetIds.SequenceEqual(new[] { 1 }));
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
        Assert.Contains("双雄", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(used);
        Assert.Equal(3, state.Player(1).Hp); // P1 had no 杀 for the duel
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Contains(21, state.Player(0).Hand); // judgment card was obtained
        Assert.DoesNotContain("双雄黑", state.Player(0).Flags); // cleared at end of turn
        Assert.Contains(2, state.DiscardPile);
    }

    [Fact]
    public async Task Mengjin_makes_ma_de_discard_a_card_after_jink()
    {
        var fixture = NewScenario(
            TopFor(["sha", "shan", "shan", "shan"], ["shan", "shan", "tao", "tao"]),
            ["pangde", "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case PlayPhaseRequest play:
                            {
                                var option = play.Options.FirstOrDefault(candidate =>
                                    candidate.Kind == PlayOptionKind.UseCard &&
                                    candidate.CardId == 1 &&
                                    candidate.TargetIds.SequenceEqual(new[] { 1 }));
                                return option is not null ? PlayerDecision.Option(option.Id) : EndPhase(play);
                            }
                            case ChooseOptionRequest option when option.Prompt.Contains("猛进"):
                                return PlayerDecision.Option("yes");
                            case ChooseTargetCardRequest target:
                                return PlayerDecision.Option(target.Options[0].Id);
                            default:
                                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                        }
                    });
                }

                if (i == 1)
                {
                    return new RespondAgent(request => request is ChooseCardsRequest choose && choose.Prompt.Contains("闪")
                        ? PlayerDecision.Cards(choose.CandidateCardIds[0])
                        : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        Assert.Contains("猛进", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(1).Hp);
        Assert.Equal(2, state.Player(1).Hand.Count);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Contains(5, state.DiscardPile); // jink
        Assert.Contains(6, state.DiscardPile); // discarded by 猛进
    }

    [Fact]
    public async Task Qinyin_after_discarding_two_cards_makes_all_characters_lose_one_hp()
    {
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
                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        case ChooseOptionRequest option when option.Prompt.Contains("琴音"):
                            return PlayerDecision.Option("lose");
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(0).Hp = 4; // with 6 hand cards -> discard 2, triggering 琴音
        Assert.Contains("琴音", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(0).Hp);
        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(3, state.Player(2).Hp);
        Assert.Equal(3, state.Player(3).Hp);
        Assert.Equal(2, state.Player(4).Hp);
        Assert.Contains(state.Log, line => line.Contains("琴音"));
    }
}
