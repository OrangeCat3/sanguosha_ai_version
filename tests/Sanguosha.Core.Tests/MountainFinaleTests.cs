using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class MountainFinaleTests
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
    public async Task Fangquan_skips_play_phase_and_grants_another_character_an_extra_turn()
    {
        var used = false;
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
                            if (!used)
                            {
                                used = true;
                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.SkillId == "放权").Id);
                            }

                            return EndPhase(play);
                        case ChooseCardsRequest choose when choose.Prompt.Contains("放权"):
                            return PlayerDecision.Cards(1);
                        case ChooseOptionRequest option when option.Prompt.Contains("放权"):
                            return PlayerDecision.Option("target:1");
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("放权", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(used);
        Assert.Equal(1, state.CurrentPlayerId); // extra turn for 孙权 right after 刘禅
        Assert.Equal(1, state.TurnNumber);
        Assert.Contains("放权", state.Player(0).UsedSkillsThisTurn);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(2, state.CurrentPlayerId); // after the extra turn, normal order resumes
        Assert.Equal(2, state.TurnNumber);
    }

    [Fact]
    public async Task Zhiba_lets_a_wu_character_pindian_with_lord_sunce_and_draw_when_winning()
    {
        var used = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["sunce", "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return new RespondAgent(request =>
                        request is ChooseCardsRequest choose && choose.Prompt.Contains("拼点")
                            ? PlayerDecision.Cards(1)
                            : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
                }

                if (i == 1)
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
                                        play.Options.Single(option => option.SkillId == "制霸").Id);
                                }

                                return EndPhase(play);
                            case ChooseCardsRequest choose when choose.Prompt.Contains("拼点"):
                                return PlayerDecision.Cards(22); // rank 9, beats Sun Ce's rank 1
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
        Assert.Contains("制霸", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(used);
        Assert.Equal(3, state.Player(0).Hand.Count); // lost pindian card 1
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(22, state.DiscardPile);
        Assert.Equal(4, state.Player(1).Hand.Count); // 6 - pindian1 + draw1 - discard2
        Assert.Contains(state.Log, line => line.Contains("制霸"));
    }

    [Fact]
    public async Task Qiaobian_draw_branch_discards_a_card_skips_drawing_and_takes_up_to_two_hand_cards()
    {
        var targetPrompts = 0;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["zhanghe", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("巧变：是否弃置一张手牌并跳过摸牌阶段"):
                            return PlayerDecision.Option("yes");
                        case ChooseCardsRequest choose when choose.Prompt.Contains("巧变"):
                            return PlayerDecision.Cards(choose.CandidateCardIds[0]);
                        case ChooseOptionRequest option when option.Prompt.Contains("巧变：选择一名其他角色"):
                            targetPrompts++;
                            return PlayerDecision.Option(targetPrompts == 1 ? "take:1" : "done");
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("巧变", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(2, targetPrompts);
        Assert.Equal(4, state.Player(0).Hand.Count); // 4 - 1 discarded + 1 stolen, no draw
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.Contains(state.Player(0).Hand, id => id is >= 5 and <= 8);
        Assert.Equal(21, state.DrawPile[0]); // draw phase was skipped
        Assert.Contains(state.Log, line => line.Contains("巧变"));
    }

    [Fact]
    public async Task Tuntian_records_losses_outside_turn_and_awakening_zaoxian_grants_jixi()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["sunquan", "dengai", "liubei", "caocao", "diaochan"],
            i => i == 0
                ? new PickFirstAgent()
                : i == 1
                    ? new RespondAgent(request =>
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
                    })
                    : new PickFirstAgent());
        var state = fixture.Engine.State;
        state.CurrentPlayerId = 0;
        fixture.Engine.DiscardFromHand(1, 5); // 邓艾 loses a card outside his turn
        Assert.Equal(1, state.Player(1).TuntianPending);

        await fixture.Engine.PlayTurnAsync(); // P0's turn; pending 屯田 is resolved at the turn boundary

        Assert.Single(state.Player(1).TianCards);
        Assert.Equal(21, state.Player(1).TianCards[0]);
        Assert.Equal(0, state.Player(1).TuntianPending);
        Assert.Equal(1, DistanceCalculator.Distance(state, 1, 4)); // seat distance 2 - 1 田

        // Meet 凿险's 3-tian condition and run 邓艾's prepare phase.
        state.Player(1).TianCards.Add(1000);
        state.Player(1).TianCards.Add(1001);
        state.CurrentPlayerId = 1;
        var maxBefore = state.Player(1).MaxHp;
        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(maxBefore - 1, state.Player(1).MaxHp);
        Assert.Contains("急袭", state.Player(1).Skills);
        Assert.Contains("凿险已觉醒", state.Player(1).Flags);
    }

    [Fact]
    public async Task Jixi_uses_a_tian_card_as_shunshouqianyang()
    {
        var used = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["sunquan", "dengai", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return new PickFirstAgent();
                }

                if (i == 1)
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
                                        play.Options.Single(option => option.SkillId == "急袭").Id);
                                }

                                return EndPhase(play);
                            case ChooseOptionRequest option when option.Prompt.Contains("急袭：选择一名其他角色"):
                                return PlayerDecision.Option("target:0");
                            case ChooseCardsRequest choose when choose.Prompt.Contains("急袭"):
                                return PlayerDecision.Cards(choose.CandidateCardIds[0]);
                            case ChooseTargetCardRequest target:
                                return PlayerDecision.Option(target.Options[0].Id);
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
        state.Player(1).Skills.Add("急袭");
        state.DrawPile.Remove(21);
        state.Player(1).TianCards.Add(21);
        state.CurrentPlayerId = 1;

        await fixture.Engine.PlayTurnAsync();

        Assert.True(used);
        Assert.Empty(state.Player(1).TianCards);
        Assert.Equal(3, state.Player(0).Hand.Count); // one card was stolen by 急袭
        Assert.Equal(4, state.Player(1).Hand.Count); // 4 + 2 draw + 1 stolen - 3 discarded
        Assert.Contains(21, state.DiscardPile);
    }

    [Fact]
    public async Task Huashen_starts_with_random_skill_and_xinsheng_learns_another_after_damage()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["zuoci", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request => request is ChooseOptionRequest option && option.Prompt.Contains("新生")
                    ? PlayerDecision.Option("yes")
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}")));
        var state = fixture.Engine.State;
        var zuoci = state.Player(0);
        Assert.Contains("化身", zuoci.Skills);
        Assert.Contains("新生", zuoci.Skills);
        Assert.Equal(2, zuoci.HuashenGenerals.Count);
        Assert.NotNull(zuoci.ActiveHuashenSkill);
        Assert.Contains(zuoci.ActiveHuashenSkill!, zuoci.Skills);
        Assert.Equal(3, zuoci.Skills.Count);

        // Reset the random 化身 state so the 新生 prompt sequence is deterministic.
        zuoci.Skills.Clear();
        zuoci.Skills.Add("化身");
        zuoci.Skills.Add("新生");
        zuoci.HuashenGenerals.Clear();
        zuoci.HuashenSkills.Clear();
        zuoci.ActiveHuashenGeneralId = null;
        zuoci.ActiveHuashenSkill = null;
        var hpBefore = zuoci.Hp;

        await fixture.Engine.DealDamageAsync(2, 0, 1);

        Assert.Equal(hpBefore - 1, zuoci.Hp);
        Assert.Single(zuoci.HuashenGenerals);
        Assert.NotNull(zuoci.ActiveHuashenSkill);
        Assert.Equal(3, zuoci.Skills.Count); // 化身 + 新生 + activated skill from new huashen card
        Assert.Contains(state.Log, line => line.Contains("新生"));
    }

    [Fact]
    public async Task Tuntian_judges_immediately_on_async_card_loss_outside_turn()
    {
        var tuntianAsked = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["sunquan", "dengai", "liubei", "caocao", "diaochan"],
            i => i != 1
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    if (request is ChooseOptionRequest option && option.Prompt.Contains("屯田"))
                    {
                        tuntianAsked = true;
                        return PlayerDecision.Option("yes");
                    }

                    throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                }));
        var state = fixture.Engine.State;
        state.CurrentPlayerId = 0;

        // Card 21 on top of DrawPile is Spade (non-Heart) from TopFor.
        await fixture.Engine.ExecuteAsync(
            Sanguosha.Core.Actions.MoveCardsAction.DiscardFromHand(1, [state.Player(1).Hand[0]]));

        Assert.True(tuntianAsked);
        Assert.Equal(0, state.Player(1).TuntianPending);
        Assert.Single(state.Player(1).TianCards);
        Assert.Equal(21, state.Player(1).TianCards[0]);
    }

    [Fact]
    public async Task Huashen_switches_active_skill_and_kingdom_at_prepare_phase()
    {
        var switched = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["zuoci", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("化身（开局）"):
                            return PlayerDecision.Option("no");
                        case ChooseOptionRequest option when option.Prompt.Contains("是否切换化身技能"):
                            return !switched ? PlayerDecision.Option("yes") : PlayerDecision.Option("no");
                        case ChooseOptionRequest option when option.Prompt.Contains("请选择要激活的化身武将技能"):
                            switched = true;
                            return PlayerDecision.Option("huashen:zhouyu:英姿");
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        var zuoci = state.Player(0);

        // Seed deterministic 2 huashen cards: caocao (魏 · 奸雄) and zhouyu (吴 · 英姿/反间).
        zuoci.Skills.Clear();
        zuoci.Skills.Add("化身");
        zuoci.Skills.Add("新生");
        zuoci.HuashenGenerals.Clear();
        zuoci.HuashenSkills.Clear();
        zuoci.HuashenGenerals.Add("caocao");
        zuoci.HuashenGenerals.Add("zhouyu");
        Sanguosha.Core.Skills.HuashenSkillPool.ActivateSkill(state, zuoci, "caocao", "奸雄");

        Assert.Equal(Sanguosha.Core.Generals.Kingdom.Wei, zuoci.Kingdom);
        Assert.Contains("奸雄", zuoci.Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(switched);
        Assert.Equal("英姿", zuoci.ActiveHuashenSkill);
        Assert.Equal("zhouyu", zuoci.ActiveHuashenGeneralId);
        Assert.Equal(Sanguosha.Core.Generals.Kingdom.Wu, zuoci.Kingdom);
        Assert.Contains("英姿", zuoci.Skills);
        Assert.DoesNotContain("奸雄", zuoci.Skills);
    }

    [Fact]
    public async Task Huashen_prepare_switch_fires_prepare_skill_and_turn_end_switch_preserves_finish_skill()
    {
        var luoshenTriggered = false;
        var biyueTriggered = false;
        var prepareSwitched = false;
        var turnEndSwitched = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["zuoci", "sunquan", "liubei", "caocao", "sunshangxiang"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("化身（开局）"):
                            return PlayerDecision.Option("no");
                        case ChooseOptionRequest option when option.Prompt.Contains("是否切换化身技能"):
                            return PlayerDecision.Option("yes");
                        case ChooseOptionRequest option when option.Prompt.Contains("请选择要激活的化身武将技能"):
                            if (!prepareSwitched)
                            {
                                prepareSwitched = true;
                                return PlayerDecision.Option("huashen:zhenji:洛神");
                            }

                            turnEndSwitched = true;
                            return PlayerDecision.Option("huashen:diaochan:闭月");
                        case ChooseOptionRequest option when option.Prompt.Contains("洛神"):
                            luoshenTriggered = true;
                            return PlayerDecision.Option("no");
                        case ChooseOptionRequest option when option.Prompt.Contains("闭月"):
                            biyueTriggered = true;
                            return PlayerDecision.Option("yes");
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}: {(request as ChooseOptionRequest)?.Prompt}");
                    }
                }));
        var state = fixture.Engine.State;
        var zuoci = state.Player(0);

        zuoci.Skills.Clear();
        zuoci.Skills.Add("化身");
        zuoci.Skills.Add("新生");
        zuoci.HuashenGenerals.Clear();
        zuoci.HuashenSkills.Clear();
        zuoci.HuashenGenerals.Add("zhenji");
        zuoci.HuashenGenerals.Add("diaochan");
        Sanguosha.Core.Skills.HuashenSkillPool.ActivateSkill(state, zuoci, "diaochan", "闭月");

        // Turn 1: PreparePhaseStart switches to 洛神 -> 洛神 immediately triggers in PreparePhase;
        // TurnEnd switches to 闭月.
        await fixture.Engine.PlayTurnAsync();

        Assert.True(prepareSwitched);
        Assert.True(luoshenTriggered);
        Assert.True(turnEndSwitched);
        Assert.Equal("闭月", zuoci.ActiveHuashenSkill);

        // Next turn for Zuoci: keep 闭月 at PreparePhaseStart, let 闭月 fire in FinishPhase,
        // then switch to 洛神 at TurnEnd.
        state.CurrentPlayerId = 0;
        prepareSwitched = false;
        var turn2SwitchCount = 0;
        var secondFixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["zuoci", "sunquan", "liubei", "caocao", "sunshangxiang"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("化身（开局）"):
                            return PlayerDecision.Option("no");
                        case ChooseOptionRequest option when option.Prompt.Contains("是否切换化身技能"):
                            turn2SwitchCount++;
                            return turn2SwitchCount == 2 ? PlayerDecision.Option("yes") : PlayerDecision.Option("no");
                        case ChooseOptionRequest option when option.Prompt.Contains("请选择要激活的化身武将技能"):
                            return PlayerDecision.Option("huashen:zhenji:倾国");
                        case ChooseOptionRequest option when option.Prompt.Contains("闭月"):
                            biyueTriggered = true;
                            return PlayerDecision.Option("yes");
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var zuoci2 = secondFixture.Engine.State.Player(0);
        zuoci2.Skills.Clear();
        zuoci2.Skills.Add("化身");
        zuoci2.Skills.Add("新生");
        zuoci2.HuashenGenerals.Clear();
        zuoci2.HuashenSkills.Clear();
        zuoci2.HuashenGenerals.Add("zhenji");
        zuoci2.HuashenGenerals.Add("diaochan");
        Sanguosha.Core.Skills.HuashenSkillPool.ActivateSkill(secondFixture.Engine.State, zuoci2, "diaochan", "闭月");

        await secondFixture.Engine.PlayTurnAsync();

        Assert.True(biyueTriggered);
        Assert.Equal("倾国", zuoci2.ActiveHuashenSkill);
    }

    [Fact]
    public async Task Ai_zuoci_switches_huashen_intelligently_and_game_view_exposes_huashen_state()
    {
        var bots = new List<Sanguosha.Core.Ai.BehaviorTreeBotAgent>();
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["zuoci", "sunquan", "liubei", "caocao", "diaochan"],
            _ =>
            {
                var bot = new Sanguosha.Core.Ai.BehaviorTreeBotAgent();
                bots.Add(bot);
                return bot;
            });
        var engine = fixture.Engine;
        Sanguosha.Core.Ai.BehaviorTreeBotAgent.BindAll(bots, engine);
        var zuoci = engine.State.Player(0);

        // Give AI Zuoci an off-turn defensive general (guojia · 遗计) and a draw general (zhouyu · 英姿),
        // starting on 遗计 so AI should switch to 英姿 for its turn, then back to 遗计 at TurnEnd.
        zuoci.Skills.Clear();
        zuoci.Skills.Add("化身");
        zuoci.Skills.Add("新生");
        zuoci.HuashenGenerals.Clear();
        zuoci.HuashenSkills.Clear();
        zuoci.HuashenGenerals.Add("guojia");
        zuoci.HuashenGenerals.Add("zhouyu");
        Sanguosha.Core.Skills.HuashenSkillPool.ActivateSkill(engine.State, zuoci, "guojia", "遗计");

        var selfView = Sanguosha.Core.Net.GameViewBuilder.Create(engine.State, 0);
        var otherView = Sanguosha.Core.Net.GameViewBuilder.Create(engine.State, 1);
        Assert.Equal(2, selfView.HuashenGenerals.Count);
        Assert.Empty(otherView.HuashenGenerals);
        Assert.Equal(2, otherView.Players[0].HuashenCount);
        Assert.Equal("郭嘉", otherView.Players[0].ActiveHuashenGeneralName);
        Assert.Equal("遗计", otherView.Players[0].ActiveHuashenSkill);

        await engine.PlayTurnAsync();

        // AI should have switched to 英姿 during its turn (triggering 英姿 log) and then switched back to 遗计 at TurnEnd.
        Assert.Contains(engine.State.Log, line => line.Contains("to [英姿]"));
        Assert.Equal("遗计", zuoci.ActiveHuashenSkill);
    }
}
