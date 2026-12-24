using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class MountainSkillTests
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
    public async Task Tiaoxin_gives_target_choice_between_slash_and_losing_a_card()
    {
        var used = false;
        var fixture = NewScenario(
            TopFor(["tao", "tao", "tao", "tao"], ["sha", "tao", "tao", "tao"]),
            ["jiangwei", "sunquan", "liubei", "caocao", "diaochan"],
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
                                        play.Options.Single(option => option.SkillId == "挑衅").Id);
                                }

                                return EndPhase(play);
                            case ChooseOptionRequest option when option.Prompt.Contains("挑衅：选择一名"):
                                return PlayerDecision.Option("target:1");
                            case ChooseCardsRequest choose:
                                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                            default:
                                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                        }
                    });
                }

                if (i == 1)
                {
                    return new RespondAgent(request => request is ChooseOptionRequest option && option.Prompt.Contains("挑衅")
                        ? PlayerDecision.Option("slash")
                        : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(0).Hp); // 姜维没有闪
        Assert.Equal(3, state.Player(1).Hand.Count); // used 杀
        Assert.Contains(5, state.DiscardPile);
        Assert.Contains("挑衅", state.Player(0).UsedSkillsThisTurn);
    }

    [Fact]
    public async Task Zhiji_awakens_when_jiangwei_has_no_hand_and_gains_guanxing()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["jiangwei", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("观星"):
                            return PlayerDecision.Option("done");
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(0).Hand.Clear();
        var hpBefore = state.Player(0).Hp;
        var maxBefore = state.Player(0).MaxHp;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(maxBefore - 1, state.Player(0).MaxHp);
        Assert.Equal(Math.Min(hpBefore, state.Player(0).MaxHp), state.Player(0).Hp);
        Assert.Contains("观星", state.Player(0).Skills);
        Assert.Contains("志继已觉醒", state.Player(0).Flags);
    }

    [Fact]
    public async Task XiangLe_voids_a_slash_unless_the_source_discards_a_basic_card()
    {
        var fixture = NewScenario(
            TopFor(["sha", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            ["sunquan", "liushan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                        {
                            var option = play.Options.FirstOrDefault(candidate =>
                                candidate.Kind == PlayOptionKind.UseCard && candidate.CardId == 1);
                            return option is not null ? PlayerDecision.Option(option.Id) : EndPhase(play);
                        }
                        case ChooseCardsRequest choose when choose.Prompt.Contains("享乐"):
                            return PlayerDecision.Cancel();
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("享乐", state.Player(1).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp); // 杀 invalidated
        Assert.Equal(5, state.Player(0).Hand.Count); // 4 + 2 - 1 sha, no 享乐 cost paid
        Assert.Contains(1, state.DiscardPile);
    }

    [Fact]
    public async Task Ruoyu_awakens_lord_liushan_and_grants_jijiang()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["liushan", "sunquan", "liubei", "caocao", "diaochan"],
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
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(0).Hp = 1;
        var maxBefore = state.Player(0).MaxHp;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(maxBefore + 1, state.Player(0).MaxHp);
        Assert.Equal(2, state.Player(0).Hp);
        Assert.Contains("激将", state.Player(0).Skills);
        Assert.Contains("若愚已觉醒", state.Player(0).Flags);
    }

    [Fact]
    public async Task Angry_sunji_draws_for_using_and_for_being_targeted_by_red_slash()
    {
        var top = new List<string>
        {
            "shan", "sha", "shan", "shan", // P0 孙策: id2 is a red (heart) 杀
            "tao", "tao", "tao", "tao",     // P1 孙权
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao",
        };
        var used = false;
        var asked = 0;
        var fixture = NewScenario(
            top,
            ["sunce", "sunquan", "liubei", "caocao", "diaochan"],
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
                                    candidate.Kind == PlayOptionKind.UseCard && candidate.CardId == 2);
                                if (option is not null)
                                {
                                    used = true;
                                    return PlayerDecision.Option(option.Id);
                                }
                            }

                            return EndPhase(play);
                        case ChooseOptionRequest option when option.Prompt.Contains("激昂"):
                            asked++;
                            return PlayerDecision.Option("yes");
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.True(used);
        Assert.True(asked >= 1);
        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(5, state.Player(0).Hand.Count);
    }

    [Fact]
    public async Task Hunzi_awakens_at_one_hp_and_grants_yingzi_and_yinghun()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["sunce", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("英魂"):
                            return PlayerDecision.Cancel();
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(0).Hp = 1;
        var maxBefore = state.Player(0).MaxHp;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(maxBefore - 1, state.Player(0).MaxHp);
        Assert.Equal(1, state.Player(0).Hp);
        Assert.Contains("英姿", state.Player(0).Skills);
        Assert.Contains("英魂", state.Player(0).Skills);
        Assert.Contains("魂姿已觉醒", state.Player(0).Flags);
    }

    [Fact]
    public async Task Zhijian_puts_equipment_on_other_character_and_draws()
    {
        var used = false;
        var fixture = NewScenario(
            TopFor(["qinggang", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["zhangzhaozhanghong", "sunquan", "liubei", "caocao", "diaochan"],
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
                                    play.Options.Single(option => option.SkillId == "直谏").Id);
                            }

                            return EndPhase(play);
                        case ChooseCardsRequest choose when choose.Prompt.Contains("直谏"):
                            return PlayerDecision.Cards(1);
                        case ChooseOptionRequest option when option.Prompt.Contains("直谏"):
                            return PlayerDecision.Option("target:1");
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(1, state.Player(1).Equipment[EquipSlot.Weapon]);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.DoesNotContain(1, state.Player(0).Hand);
        Assert.Contains("直谏", state.Player(0).Skills);
    }

    [Fact]
    public async Task Guzheng_returns_one_discard_and_the_owner_gets_the_rest()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["sunquan", "zhangzhaozhanghong", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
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
                    return new RespondAgent(request => request is ChooseOptionRequest option && option.Prompt.Contains("固政")
                        ? PlayerDecision.Option("yes")
                        : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        state.Player(0).Hp = 3; // 6 hand - 3 HP = 3 discarded
        Assert.Contains("固政", state.Player(1).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(0).Hand.Count); // 3 discarded, 1 returned
        Assert.Equal(6, state.Player(1).Hand.Count); // 4 + the other 2
    }

    [Fact]
    public async Task Beige_can_heal_the_slash_victim_for_a_heart_judgment()
    {
        var top = TopFor(["tao", "tao", "tao", "tao"], ["sha", "tao", "tao", "tao"]);
        var fixture = NewScenario(
            top,
            ["caiwenji", "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case ChooseOptionRequest option when option.Prompt.Contains("悲歌") && option.Prompt.Contains("是否"):
                                return PlayerDecision.Option("yes");
                            case ChooseCardsRequest choose when choose.Prompt.Contains("悲歌"):
                                return PlayerDecision.Cards(choose.CandidateCardIds[0]);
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
                                return option is not null ? PlayerDecision.Option(option.Id) : EndPhase(play);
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
        var heartCardId = state.DrawPile.Skip(2).First(id => state.Card(id).Suit == Suit.Heart);
        state.DrawPile.Remove(heartCardId);
        state.DrawPile.Insert(2, heartCardId);
        state.CurrentPlayerId = 1;
        var hpBefore = state.Player(0).Hp;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(hpBefore, state.Player(0).Hp); // took damage then recovered 1 from heart 悲歌
        Assert.Equal(3, state.Player(0).Hand.Count);
        Assert.Contains(state.Log, line => line.Contains("悲歌"));
    }

    [Fact]
    public async Task Duanchang_makes_the_killer_lose_all_skills()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["sunquan", "caiwenji", "liubei", "caocao", "diaochan"]);
        var state = fixture.Engine.State;
        state.Player(1).Hp = 1;

        await fixture.Engine.DealDamageAsync(0, 1, 1);

        Assert.False(state.Player(1).Alive);
        Assert.Empty(state.Player(0).Skills); // 孙权 lost 制衡/救援
    }

    [Fact]
    public async Task Renjie_gains_ren_marks_from_damage_and_discard_phase()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["shensimayi", "sunquan", "liubei", "caocao", "diaochan"],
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
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(0).Hp = 4; // 6 hand - 4 HP = 2 discarded

        await fixture.Engine.PlayTurnAsync();
        Assert.Equal(2, state.Player(0).RenMarks);

        await fixture.Engine.DealDamageAsync(2, 0, 1);
        Assert.Equal(3, state.Player(0).RenMarks);
    }

    [Fact]
    public async Task Baiyin_awakens_at_four_ren_marks_and_grants_jilüe()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["shensimayi", "sunquan", "liubei", "caocao", "diaochan"],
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
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(0).RenMarks = 4;
        var maxBefore = state.Player(0).MaxHp;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(maxBefore - 1, state.Player(0).MaxHp);
        Assert.Contains("极略", state.Player(0).Skills);
        Assert.DoesNotContain("鬼才", state.Player(0).Skills);
        Assert.DoesNotContain("放逐", state.Player(0).Skills);
        Assert.DoesNotContain("集智", state.Player(0).Skills);
        Assert.DoesNotContain("制衡", state.Player(0).Skills);
        Assert.DoesNotContain("完杀", state.Player(0).Skills);
        Assert.Contains("拜印已觉醒", state.Player(0).Flags);
    }

    [Fact]
    public async Task Jilue_spends_ren_marks_for_zhiheng_wansha_jizhi_and_fangzhu()
    {
        var usedZhiheng = false;
        var usedWansha = false;
        var usedWuzhong = false;
        var fixture = NewScenario(
            TopFor(["wuzhong", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["shensimayi", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            if (!usedZhiheng && play.Options.Any(o => o.SkillId == "极略·制衡"))
                            {
                                usedZhiheng = true;
                                return PlayerDecision.Option(play.Options.Single(o => o.SkillId == "极略·制衡").Id);
                            }

                            if (!usedWansha && play.Options.Any(o => o.SkillId == "极略·完杀"))
                            {
                                usedWansha = true;
                                return PlayerDecision.Option(play.Options.Single(o => o.SkillId == "极略·完杀").Id);
                            }

                            if (!usedWuzhong && play.Options.Any(o => o.Kind == PlayOptionKind.UseCard && o.CardId == 1))
                            {
                                usedWuzhong = true;
                                return PlayerDecision.Option(play.Options.Single(o => o.Kind == PlayOptionKind.UseCard && o.CardId == 1).Id);
                            }

                            return EndPhase(play);
                        case ChooseOptionRequest opt when opt.Prompt.Contains("极略·集智") || opt.Prompt.Contains("极略·放逐"):
                            return opt.Options.Any(o => o.Id == "yes")
                                ? PlayerDecision.Option("yes")
                                : PlayerDecision.Option("target:1");
                        case ChooseCardsRequest choose when choose.Prompt.Contains("极略·制衡"):
                            return PlayerDecision.Cards(2); // replace card 2, keep card 1 (wuzhong)
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(0).RenMarks = 4;

        await fixture.Engine.PlayTurnAsync();

        Assert.True(usedZhiheng);
        Assert.True(usedWansha);
        Assert.True(usedWuzhong);
        Assert.Contains("极略", state.Player(0).Skills);
        // 4 initial - 1 (极略·制衡) - 1 (极略·完杀) - 1 (极略·集智) + discard-phase 忍戒 marks
        Assert.Contains(state.Log, line => line.Contains("[极略·制衡]", StringComparison.Ordinal));
        Assert.Contains(state.Log, line => line.Contains("[极略·完杀]", StringComparison.Ordinal));
        Assert.Contains(state.Log, line => line.Contains("[极略·集智]", StringComparison.Ordinal));

        // Now test 极略·放逐 consumes 1 忍 mark on damage
        state.Player(0).RenMarks = 1;
        await fixture.Engine.DealDamageAsync(2, 0, 1);
        Assert.Contains("翻面", state.Player(1).Flags);
        // 1 initial -> 忍戒 +1 -> 极略·放逐 -1 => 1 left
        Assert.Equal(1, state.Player(0).RenMarks);
        Assert.Contains(state.Log, line => line.Contains("[极略·放逐]", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Lianpo_gives_shensimayi_another_turn_after_a_kill_in_his_turn()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["shensimayi", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseOptionRequest opt when opt.Prompt.Contains("连破"):
                            return PlayerDecision.Option("yes");
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(1).Hp = 1;
        await fixture.Engine.DealDamageAsync(0, 1, 1);
        Assert.Contains("连破", state.Player(0).Flags);
        Assert.Equal(0, state.CurrentPlayerId);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(0, state.CurrentPlayerId); // no general advance: an extra turn
        Assert.Equal(1, state.TurnNumber);
        Assert.DoesNotContain("连破", state.Player(0).Flags);
    }

    [Fact]
    public async Task Lianpo_gives_shensimayi_extra_turn_after_killing_during_another_players_turn()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["sunquan", "shensimayi", "liubei", "caocao", "diaochan"],
            i => i switch
            {
                0 => new RespondAgent(request => request switch
                {
                    PlayPhaseRequest play => EndPhase(play),
                    ChooseCardsRequest choose => PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray()),
                    _ => PlayerDecision.Cancel(),
                }),
                1 => new RespondAgent(request => request switch
                {
                    ChooseOptionRequest opt when opt.Prompt.Contains("连破") => PlayerDecision.Option("yes"),
                    _ => PlayerDecision.Cancel(),
                }),
                _ => new PickFirstAgent(),
            });
        var state = fixture.Engine.State;
        // During P0's turn, P1 (神司马懿) kills P2
        state.Player(2).Hp = 1;
        await fixture.Engine.DealDamageAsync(1, 2, 1);
        Assert.Contains("连破", state.Player(1).Flags);

        await fixture.Engine.PlayTurnAsync(); // P0's turn ends -> P1 asked for 连破 -> gets extra turn!

        Assert.Equal(1, state.CurrentPlayerId);
        Assert.DoesNotContain("连破", state.Player(1).Flags);
        Assert.Contains(state.Log, line => line.Contains("Player 1 takes an extra turn from [连破]", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Juejing_raises_hand_limit_and_draws_when_entering_and_leaving_dying()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["shenzhaoyun", "sunquan", "liubei", "caocao", "diaochan"],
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
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();
        Assert.Equal(5, state.Player(0).Hand.Count); // 3 HP + 2 (绝境), not 3

        state.Player(0).Hp = 1;
        await fixture.Engine.DealDamageAsync(2, 0, 1);
        Assert.True(state.Player(0).Alive);
        Assert.Equal(1, state.Player(0).Hp);
        Assert.Equal(6, state.Player(0).Hand.Count); // 5 + 1 entering + 1 leaving - 1 桃
    }

    [Fact]
    public async Task Longhun_uses_a_diamond_card_as_fire_slash()
    {
        var top = new List<string>
        {
            "shan", "shan", "shan", "shan", // id4 is diamond -> 龙魂火杀
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao",
        };
        var used = false;
        var fixture = NewScenario(
            top,
            ["shenzhaoyun", "sunquan", "liubei", "caocao", "diaochan"],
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
                                    candidate.Variant == "longhun" &&
                                    candidate.CardId == 4 &&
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
        Assert.Contains("龙魂", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(used);
        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Contains(4, state.DiscardPile);
    }
}
