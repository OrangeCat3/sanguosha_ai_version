using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Net;

namespace Sanguosha.Core.Tests;

public class WindSkillTests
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
    public async Task Jushou_draws_three_and_skips_the_users_next_turn()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["caoren", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            return PlayerDecision.Option(
                                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseOptionRequest option when option.Prompt.Contains("据守"):
                            return PlayerDecision.Option("yes");
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("据守", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(8, state.Player(0).Hand.Count); // 6 after draw, -1 discard, +3 据守
        Assert.Contains("翻面", state.Player(0).Flags);
        Assert.Equal(1, state.TurnNumber);
        Assert.Equal(1, state.CurrentPlayerId);

        // Simulate the turn marker coming back around to 曹仁: his flipped turn is skipped.
        state.CurrentPlayerId = 0;
        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(1, state.TurnNumber);
        Assert.Equal(1, state.CurrentPlayerId);
        Assert.DoesNotContain("翻面", state.Player(0).Flags);
    }

    [Fact]
    public async Task Liegong_condition_lets_huangzhong_forbid_jink()
    {
        var fixture = NewScenario(
            TopFor(["sha", "shan", "shan", "shan"], ["shan", "shan", "tao", "tao"]),
            ["huangzhong", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("烈弓"):
                            return PlayerDecision.Option("yes");
                        case PlayPhaseRequest play:
                        {
                            var option = play.Options.FirstOrDefault(candidate =>
                                candidate.Kind == PlayOptionKind.UseCard && candidate.CardId == 1);
                            return option is not null
                                ? PlayerDecision.Option(option.Id)
                                : PlayerDecision.Option(play.Options.Single(x => x.Kind == PlayOptionKind.EndPhase).Id);
                        }
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(0).Hp = 4; // target has 4 cards: 4 >= 黄忠's HP, so 烈弓 applies
        Assert.Contains("烈弓", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(4, state.Player(1).Hand.Count);
        Assert.Equal(4, state.Player(0).Hp);
    }

    [Fact]
    public async Task Kuanggu_heals_weiyan_after_damaging_an_adjacent_player()
    {
        var fixture = NewScenario(
            TopFor(["sha", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            ["weiyan", "sunquan", "liubei", "caocao", "diaochan"],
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
                            return option is not null
                                ? PlayerDecision.Option(option.Id)
                                : PlayerDecision.Option(play.Options.Single(x => x.Kind == PlayOptionKind.EndPhase).Id);
                        }
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(0).Hp = 3;
        Assert.Contains("狂骨", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(0).Hp); // 3 + 1 healed by 狂骨
        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Contains(1, state.DiscardPile);
    }

    [Fact]
    public async Task Tianxiang_transfers_damage_and_the_new_target_draws_lost_hp()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["xiaoqiao", "liubei", "caocao", "guanyu", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("天香") &&
                                                              option.Prompt.Contains("是否"):
                            return PlayerDecision.Option("yes");
                        case ChooseCardsRequest choose when choose.Prompt.Contains("天香"):
                            return PlayerDecision.Cards(2); // heart 闪 (id 2: index 1 -> heart)
                        case ChooseOptionRequest option when option.Prompt.Contains("选择转移伤害"):
                            return PlayerDecision.Option("target:1");
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("天香", state.Player(0).Skills);
        Assert.Contains("红颜", state.Player(0).Skills);
        var handBefore = state.Player(1).Hand.Count;

        await fixture.Engine.DealDamageAsync(2, 0, 1);

        Assert.Equal(4, state.Player(0).Hp); // 小乔 (主公) did not take the damage
        Assert.Equal(3, state.Player(1).Hp); // 刘备 took it instead
        Assert.Equal(3, state.Player(0).Hand.Count);
        Assert.Equal(handBefore + 1, state.Player(1).Hand.Count); // +1 drawn for having lost 1 HP
        Assert.Contains(2, state.DiscardPile);
        Assert.Contains(21, state.Player(1).Hand); // drew 1 card for having lost 1 HP
    }

    [Fact]
    public async Task Hongyan_treats_spade_delayed_trick_judgment_as_heart()
    {
        var top = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            top.Add("shan");
        }

        top.Add("sha");  // id 21: spade judgment card (would normally fail 乐不思蜀)
        top.Add("tao");  // id 22
        top.Add("tao");  // id 23
        top.Add("lebu"); // id 24
        var playPhaseSeen = false;
        var fixture = NewScenario(
            top,
            ["xiaoqiao", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            playPhaseSeen = true;
                            return PlayerDecision.Option(
                                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        case ChooseOptionRequest:
                            return PlayerDecision.Cancel();
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.DrawPile.Remove(24);
        state.Player(0).JudgmentArea.Add(24);
        Assert.Contains("红颜", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(playPhaseSeen);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Empty(state.Player(0).JudgmentArea);
        Assert.Contains(24, state.DiscardPile);
    }

    [Fact]
    public async Task Guidao_replaces_a_lightning_spade_judgment_with_a_safe_black_card()
    {
        var top = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            top.Add("shan");
        }

        top.Add("sha");      // id 21: index 20 -> spade, rank 8 -> lightning would hit
        top.Add("tao");      // id 22
        top.Add("tao");      // id 23
        top.Add("shandian"); // id 24: moved to 张角's judgment area
        var fixture = NewScenario(
            top,
            ["zhangjiao", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("鬼道"):
                            return PlayerDecision.Option("yes");
                        case ChooseCardsRequest choose when choose.Prompt.Contains("鬼道"):
                            return PlayerDecision.Cards(1); // spade rank A (black, safe from lightning)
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
        state.DrawPile.Remove(24);
        state.Player(0).JudgmentArea.Add(24);
        Assert.Contains("鬼道", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(0).Hp); // avoided 3 thunder damage by replacing judgment
        Assert.Empty(state.Player(0).JudgmentArea);
        Assert.Contains(24, state.Player(1).JudgmentArea); // lightning moved on to the next player
        Assert.Contains(1, state.DiscardPile); // replacement card enters discard pile after judgment
        Assert.Contains(21, state.Player(0).Hand); // 张角【鬼道】获得原判定牌
    }

    [Fact]
    public async Task Leiji_after_zhangjiao_plays_jink_can_deal_two_thunder_damage_on_spade()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "tao", "tao"], ["sha", "tao", "tao", "tao"]),
            ["zhangjiao", "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    var discardedFirstTurn = false;
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case PlayPhaseRequest play:
                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                            case ChooseCardsRequest choose when choose.Prompt.Contains("弃牌阶段"):
                                if (!discardedFirstTurn)
                                {
                                    discardedFirstTurn = true;
                                    return PlayerDecision.Cards(3, 4); // keep both 闪 for 雷击
                                }

                                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                            case ChooseCardsRequest choose:
                                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                            case ChooseOptionRequest option when option.Prompt.Contains("鬼道"):
                                return PlayerDecision.Option("no");
                            case ChooseOptionRequest option when option.Prompt.Contains("雷击"):
                                return PlayerDecision.Option("target:1");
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

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        Assert.Contains("雷击", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync(); // 张角 prepares / discards two 桃, keeps both 闪
        await fixture.Engine.PlayTurnAsync(); // 孙权 attacks; 张角 plays 闪 -> 雷击 spade judgment

        Assert.Equal(4, state.Player(0).Hp);
        Assert.Equal(2, state.Player(1).Hp); // 2 thunder damage
        Assert.Equal(3, state.Player(0).Hand.Count);
        Assert.Contains(25, state.DiscardPile); // judgment card
    }

    [Fact]
    public async Task Shensu_simplified_discards_equipment_to_treat_it_as_slash()
    {
        var fixture = NewScenario(
            TopFor(["qinggang", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            ["xiahouyuan", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                        {
                            var option = play.Options.FirstOrDefault(candidate => candidate.SkillId == "神速");
                            return option is not null
                                ? PlayerDecision.Option(option.Id)
                                : PlayerDecision.Option(play.Options.Single(x => x.Kind == PlayOptionKind.EndPhase).Id);
                        }
                        case ChooseOptionRequest option when option.Prompt.Contains("神速：选择【杀】的目标"):
                            return PlayerDecision.Option("target:1");
                        case ChooseCardsRequest choose when choose.Prompt.Contains("神速"):
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(0).Hand.Remove(1);
        state.Player(0).Equipment[EquipSlot.Weapon] = 1;
        Assert.Contains("神速", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.Empty(state.Player(0).Equipment);
        Assert.Contains(1, state.DiscardPile);
        Assert.Equal(0, state.ShaUsesThisPlayPhase); // skill-generated 杀 (simplified) did not use the normal 杀 count
        Assert.Contains("神速", state.Player(0).UsedSkillsThisTurn);
        Assert.Equal(5, state.Player(0).Hand.Count);
    }

    [Fact]
    public async Task Huangtian_lets_a_qun_player_give_a_jink_or_lightning_to_lord_zhangjiao()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "tao", "tao", "tao"], extraDrawCards: 4),
            ["zhangjiao", "lvbu", "sunquan", "liubei", "caocao"],
            i => i == 0
                ? new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            return PlayerDecision.Option(
                                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        case ChooseOptionRequest option when option.Prompt.Contains("鬼道"):
                            return PlayerDecision.Option("no");
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                })
                : i == 1
                    ? new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case PlayPhaseRequest play:
                            {
                                var option = play.Options.FirstOrDefault(candidate => candidate.SkillId == "黄天");
                                return option is not null
                                    ? PlayerDecision.Option(option.Id)
                                    : PlayerDecision.Option(play.Options.Single(x => x.Kind == PlayOptionKind.EndPhase).Id);
                            }
                            case ChooseCardsRequest choose when choose.Prompt.Contains("黄天"):
                                return PlayerDecision.Cards(5);
                            case ChooseCardsRequest choose:
                                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                            default:
                                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                        }
                    })
                    : new PickFirstAgent());
        var state = fixture.Engine.State;
        Assert.Contains("黄天", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync(); // 张角
        await fixture.Engine.PlayTurnAsync(); // 吕布 gives 黄天 card

        Assert.Contains(5, state.Player(0).Hand);
        Assert.DoesNotContain(5, state.Player(1).Hand);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Equal(4, state.Player(1).Hand.Count);
    }

    [Fact]
    public async Task Guidao_exposes_revealed_judgment_card_before_decision_and_can_play_black_equipment()
    {
        var top = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            top.Add("tao");
        }

        top.Add("sha");      // id 21: spade 8 -> lightning would hit
        top.Add("tao");      // id 22
        top.Add("tao");      // id 23
        top.Add("shandian"); // id 24: placed in 张角's judgment area

        GameEngine? capturedEngine = null;
        string? seenPrompt = null;
        CardView? seenPendingCard = null;
        string? seenPendingReason = null;
        var logAlreadyRevealed = false;
        var equipBlackCardId = 1; // index 0 -> Spade A

        var fixture = NewScenario(
            top,
            ["zhangjiao", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("鬼道"):
                        {
                            seenPrompt = option.Prompt;
                            var view = GameViewBuilder.Create(capturedEngine!.State, 0);
                            seenPendingCard = view.PendingJudgmentCard;
                            seenPendingReason = view.PendingJudgmentReason;
                            logAlreadyRevealed = capturedEngine.State.Log.Any(line =>
                                line.Contains("reveals judgment card", StringComparison.Ordinal));
                            return PlayerDecision.Option("yes");
                        }
                        case ChooseCardsRequest choose when choose.Prompt.Contains("鬼道"):
                            return PlayerDecision.Cards(equipBlackCardId);
                        case PlayPhaseRequest play:
                            return PlayerDecision.Option(
                                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        capturedEngine = fixture.Engine;
        var state = fixture.Engine.State;
        // 清空张角手牌中的黑牌，只保留一张装备区黑色牌，验证装备区黑牌也能发动【鬼道】
        state.Player(0).Hand.Clear();
        state.Player(0).Equipment[EquipSlot.Weapon] = equipBlackCardId;
        state.DrawPile.Remove(24);
        state.Player(0).JudgmentArea.Add(24);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(logAlreadyRevealed);
        Assert.NotNull(seenPendingCard);
        Assert.Equal(21, seenPendingCard!.CardId);
        Assert.Equal("闪电", seenPendingReason);
        Assert.NotNull(seenPrompt);
        Assert.Contains("闪电", seenPrompt);
        Assert.Contains("杀", seenPrompt);
        Assert.Equal(4, state.Player(0).Hp); // avoided lightning
        Assert.Empty(state.Player(0).Equipment); // black equipment was played
        Assert.Contains(21, state.Player(0).Hand); // 张角获得原判定牌
        Assert.Contains(equipBlackCardId, state.DiscardPile); // 打出的装备牌在判定生效后进入弃牌堆
    }

    [Fact]
    public async Task Guidao_triggers_before_Tiandu_even_when_Guojia_sits_ahead_of_Zhangjiao()
    {
        var top = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            top.Add("tao");
        }

        top.Add("tao");  // id 21: index 20 -> Spade 8 (non-heart -> lebu would take effect)
        top.Add("tao");  // id 22
        top.Add("tao");  // id 23
        top.Add("lebu"); // id 24: placed in 郭嘉's judgment area

        var eventsOrder = new List<string>();
        var fixture = NewScenario(
            top,
            ["guojia", "zhangjiao", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case ChooseOptionRequest option when option.Prompt.Contains("天妒"):
                                eventsOrder.Add("天妒");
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
                            case ChooseOptionRequest option when option.Prompt.Contains("鬼道"):
                                eventsOrder.Add("鬼道");
                                return PlayerDecision.Option("yes");
                            case ChooseCardsRequest choose when choose.Prompt.Contains("鬼道"):
                                return PlayerDecision.Cards(5); // index 4 -> Spade 5
                            default:
                                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                        }
                    });
                }

                return new PickFirstAgent();
            });

        var state = fixture.Engine.State;
        state.DrawPile.Remove(24);
        state.Player(0).JudgmentArea.Add(24);

        await fixture.Engine.PlayTurnAsync();

        // 即使郭嘉(0号位)在张角(1号位)之前，张角仍先发动【鬼道】，郭嘉在判定生效后发动【天妒】拿走最终判定牌(5)
        Assert.Equal(["鬼道", "天妒"], eventsOrder);
        Assert.Contains(21, state.Player(1).Hand); // 张角获得原判定牌
        Assert.Contains(5, state.Player(0).Hand);  // 郭嘉天妒获得改判后的最终判定牌
    }

    [Fact]
    public async Task Zhangjiao_double_jink_against_Wushuang_triggers_Leiji_twice_consecutively()
    {
        // 张角(0) 与 吕布(1) 对局：吕布出杀(无双需2闪)，张角打出2张闪，应连续触发2次【雷击】判定。
        var top = TopFor(["shan", "shan", "tao", "tao"], ["sha", "tao", "tao", "tao"], extraDrawCards: 8);
        var leijiCount = 0;
        var fixture = NewScenario(
            top,
            ["zhangjiao", "lvbu", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    var discardedFirstTurn = false;
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case PlayPhaseRequest play:
                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                            case ChooseCardsRequest choose when choose.Prompt.Contains("弃牌阶段"):
                                if (!discardedFirstTurn)
                                {
                                    discardedFirstTurn = true;
                                    return PlayerDecision.Cards(3, 4); // keep both 闪
                                }

                                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                            case ChooseCardsRequest choose:
                                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                            case ChooseOptionRequest option when option.Prompt.Contains("鬼道"):
                                return PlayerDecision.Option("no");
                            case ChooseOptionRequest option when option.Prompt.Contains("雷击"):
                                leijiCount++;
                                return PlayerDecision.Option("target:1");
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
                                var slash = play.Options.FirstOrDefault(candidate =>
                                    candidate.Kind == PlayOptionKind.UseCard &&
                                    candidate.CardId == 5 &&
                                    candidate.TargetIds.SequenceEqual(new[] { 0 }));
                                return slash is not null
                                    ? PlayerDecision.Option(slash.Id)
                                    : PlayerDecision.Option(play.Options.Single(x => x.Kind == PlayOptionKind.EndPhase).Id);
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

        await fixture.Engine.PlayTurnAsync(); // 张角回合
        await fixture.Engine.PlayTurnAsync(); // 吕布出无双杀 -> 张角出2张闪 -> 连续触发2次雷击

        Assert.Equal(2, leijiCount);
    }
}
