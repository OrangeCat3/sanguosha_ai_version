using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;
using Sanguosha.Core.Skills;
using Sanguosha.Core.Skills.Active;
using Sanguosha.Core.Skills.Modifiers;

namespace Sanguosha.Core.Tests;

public class ModularSkillArchitectureTests
{
    private static GameEngine CreateEngine(
        IPlayerAgent agent0,
        IPlayerAgent agent1,
        string general0 = "guanyu",
        string general1 = "zhangfei",
        int initialHandSize = 0)
    {
        var setup = new GameSetup
        {
            Seed = 202604,
            Deck = ClassicDeck.CreateOlMilitaryStruggleDeck(),
            ShuffleDeck = false,
            InitialHandSize = initialHandSize,
            FixedIdentities = [Identity.Lord, Identity.Rebel],
            Players =
            [
                new PlayerSetup("P0", general0),
                new PlayerSetup("P1", general1),
            ],
        };
        return new GameEngine(setup, new Dictionary<int, IPlayerAgent>
        {
            [0] = agent0,
            [1] = agent1,
        });
    }

    [Fact]
    public void SkillRegistry_exposes_migrated_active_modifier_and_trigger_skills()
    {
        foreach (var activeName in new[]
                 {
                     "制衡", "苦肉", "仁德", "反间", "离间", "青囊", "结姻",
                     "神速", "蛊惑", "强袭", "驱虎", "天义", "缔盟", "乱武",
                     "急袭", "挑衅", "放权", "直谏", "攻心", "业炎", "无前", "神愤",
                     "酒诗", "心战", "眩惑", "甘露", "陷阵", "明策",
                     "激将", "黄天", "制霸",
                 })
        {
            Assert.NotNull(SkillRegistry.FindActive(activeName));
        }

        foreach (var modifierName in new[]
                 {
                     "马术", "飞影", "屯田", "咆哮", "奇才", "绝境", "血裔", "空城", "谦逊", "帷幕", "克己",
                     "无双", "肉林", "祸首", "巨象",
                     "红颜", "八阵", "完杀", "禁酒",
                 })
        {
            Assert.IsAssignableFrom<RuleModifierSkill>(SkillRegistry.Find(modifierName));
        }

        foreach (var viewAsName in new[]
                 {
                     "武圣", "龙胆", "倾国", "奇袭", "国色", "急救", "武神",
                     "连环", "火计", "看破", "双雄", "酒池", "断粮", "龙魂", "乱击",
                 })
        {
            Assert.IsAssignableFrom<ViewAsSkill>(SkillRegistry.Find(viewAsName));
        }

        foreach (var triggerName in new[]
                 {
                     "志继", "若愚", "魂姿", "拜印", "凿险", "英魂", "观星", "洛神",
                     "巧变", "再起", "涉猎", "突袭", "英姿", "裸衣", "好施", "七星",
                     "忍戒", "固政", "琴音", "旋风",
                     "据守", "闭月", "崩坏", "狂风", "大雾", "举荐",
                     "落英", "伤逝", "连营", "枭姬",
                     "狂暴", "智迟", "断肠", "挥泪", "武魂", "连破",
                     "激昂", "享乐", "流离", "毅重", "铁骑", "烈弓", "雷击", "猛进",
                     "破军", "悲歌", "烈刃", "无谋", "集智", "天香", "狂骨",
                     "涅槃", "不屈", "补益",
                     "护驾", "救援", "颂威", "激将", "化身",
                 })
        {
            var triggerSkill = Assert.IsAssignableFrom<Skill>(SkillRegistry.Find(triggerName));
            Assert.NotEmpty(triggerSkill.TriggerEvents);
        }

        // Every skill in GeneralCatalog plus derived skills (急袭, 极略) must be registered (140/140).
        var allCatalogSkills = GeneralCatalog.All
            .SelectMany(general => general.Skills)
            .Concat(["急袭", "极略"])
            .Distinct()
            .ToArray();
        foreach (var skillName in allCatalogSkills)
        {
            Assert.NotNull(SkillRegistry.Find(skillName));
        }

        Assert.Equal(allCatalogSkills.Length, SkillRegistry.AllSkillNames.Count);
        Assert.Equal(140, SkillRegistry.AllSkillNames.Count);
        Assert.Contains(GameEventType.GameStart, SkillRegistry.Find("化身")!.TriggerEvents);
        Assert.Contains(GameEventType.JinkRequested, SkillRegistry.Find("护驾")!.TriggerEvents);
        Assert.Contains(GameEventType.SlashRequested, SkillRegistry.Find("激将")!.TriggerEvents);
        Assert.Contains(GameEventType.DyingPeachUsed, SkillRegistry.Find("救援")!.TriggerEvents);
        Assert.Contains(GameEventType.JudgmentPhaseFinished, SkillRegistry.Find("颂威")!.TriggerEvents);

        Assert.True(SkillRegistry.Find("激昂")!.Priority > SkillRegistry.Find("享乐")!.Priority);
        Assert.True(SkillRegistry.Find("享乐")!.Priority > SkillRegistry.Find("流离")!.Priority);
        Assert.True(SkillRegistry.Find("流离")!.Priority > SkillRegistry.Find("毅重")!.Priority);
        Assert.True(SkillRegistry.Find("铁骑")!.Priority > SkillRegistry.Find("烈弓")!.Priority);
        Assert.True(SkillRegistry.Find("破军")!.Priority > SkillRegistry.Find("悲歌")!.Priority);
        Assert.True(SkillRegistry.Find("悲歌")!.Priority > SkillRegistry.Find("烈刃")!.Priority);
        Assert.True(SkillRegistry.Find("无谋")!.Priority > SkillRegistry.Find("集智")!.Priority);
        Assert.True(SkillRegistry.Find("涅槃")!.Priority > SkillRegistry.Find("不屈")!.Priority);
        Assert.True(SkillRegistry.Find("不屈")!.Priority > SkillRegistry.Find("补益")!.Priority);
        Assert.True(SkillRegistry.Find("补益")!.Priority > SkillRegistry.Find("酒诗")!.Priority);

        var luoying = Assert.IsAssignableFrom<Skill>(SkillRegistry.Find("落英"));
        var shangshi = Assert.IsAssignableFrom<Skill>(SkillRegistry.Find("伤逝"));
        var lianying = Assert.IsAssignableFrom<Skill>(SkillRegistry.Find("连营"));
        var tuntian = Assert.IsAssignableFrom<RuleModifierSkill>(SkillRegistry.Find("屯田"));
        Assert.Contains(GameEventType.AfterCardsMoved, luoying.TriggerEvents);
        Assert.Contains(GameEventType.AfterCardsMoved, tuntian.TriggerEvents);
        Assert.Contains(GameEventType.TurnStart, tuntian.TriggerEvents);
        Assert.True(luoying.Priority > shangshi.Priority);
        Assert.True(shangshi.Priority > lianying.Priority);

        var jueqing = Assert.IsType<JueqingSkill>(SkillRegistry.Find("绝情"));
        var wuyan = Assert.IsType<WuyanSkill>(SkillRegistry.Find("无言"));
        Assert.Contains(GameEventType.BeforeDamage, jueqing.TriggerEvents);
        Assert.Contains(GameEventType.BeforeDamage, wuyan.TriggerEvents);
        Assert.True(jueqing.Priority > wuyan.Priority);
    }

    [Fact]
    public async Task Custom_ActiveSkill_registered_on_engine_executes_via_atomic_actions()
    {
        var usedCustom = false;
        var agent0 = new ScriptedAgent(request =>
        {
            if (request is PlayPhaseRequest play)
            {
                if (!usedCustom)
                {
                    var customOpt = play.Options.FirstOrDefault(o => o.SkillId == "燃血");
                    if (customOpt is not null)
                    {
                        usedCustom = true;
                        return PlayerDecision.Option(customOpt.Id);
                    }
                }

                return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
            }

            if (request is ChooseCardsRequest choose)
            {
                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
            }

            return PlayerDecision.Cancel();
        });
        var engine = CreateEngine(agent0, new ScriptedAgent(_ => PlayerDecision.Cancel()));

        var p0 = engine.State.Player(0);
        var hpBefore = p0.Hp;
        p0.Skills.Add("燃血");
        engine.RegisterSkill(new TestBurnBloodActiveSkill());

        await engine.PlayTurnAsync();

        Assert.True(usedCustom);
        // 失去 1 点体力 + 摸牌阶段 2 张 + 技能摸 3 张 = 5 张手牌（若超出上限会被弃牌，此处 hpBefore=5 -> hpAfter=4，弃牌后保留 4 张）
        Assert.Equal(hpBefore - 1, p0.Hp);
        Assert.Equal(p0.Hp, p0.Hand.Count);
        Assert.Contains("燃血", p0.UsedSkillsThisTurn);
    }

    [Fact]
    public async Task Custom_RuleModifierSkill_registered_on_engine_applies_to_limits_and_targets()
    {
        var slashOffered = false;
        var guoheOffered = false;
        var engine = CreateEngine(
            new ScriptedAgent(req =>
            {
                if (req is PlayPhaseRequest play)
                {
                    slashOffered |= play.Options.Any(o => o.Kind == PlayOptionKind.UseCard && o.CardName == "杀");
                    guoheOffered |= play.Options.Any(o => o.Kind == PlayOptionKind.UseCard && o.CardName == "过河拆桥");
                    return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
                }

                return PlayerDecision.Cancel();
            }),
            new ScriptedAgent(_ => PlayerDecision.Cancel()));

        var p0 = engine.State.Player(0);
        var p1 = engine.State.Player(1);
        p0.Skills.Add("测试扩库");
        p1.Skills.Add("测试护盾");
        engine.RegisterSkill(new TestHandLimitAndSlashModifierSkill());
        engine.RegisterSkill(new TestSlashShieldModifierSkill());

        // 给 P0 塞一张【杀】和一张【过河拆桥】，给 P1 塞一张手牌以便成为过河拆桥目标。
        var shaId = engine.State.DrawPile.First(id => engine.State.Card(id).DefinitionId == "sha");
        engine.State.DrawPile.Remove(shaId);
        p0.Hand.Add(shaId);
        var guoheId = engine.State.DrawPile.First(id => engine.State.Card(id).DefinitionId == "guohe");
        engine.State.DrawPile.Remove(guoheId);
        p0.Hand.Add(guoheId);
        await engine.DrawCardsAsync(0, 3);
        await engine.DrawCardsAsync(1, 1);

        // 回合摸 2 张后 P0 共 7 张手牌，等于 Hp(4) + 自定义手牌上限(+3)，不应触发弃牌询问。
        await engine.PlayTurnAsync();
        Assert.Equal(p0.Hp + 3, p0.Hand.Count);
        Assert.False(slashOffered);
        Assert.True(guoheOffered);
    }

    [Fact]
    public async Task BeforeDamage_priority_runs_Jueqing_before_Wuyan_regardless_of_seat_order()
    {
        // P0（座次更靠前、当前回合者）为徐庶【无言】，P1 为张春华【绝情】。
        var engine = CreateEngine(
            new ScriptedAgent(_ => PlayerDecision.Cancel()),
            new ScriptedAgent(_ => PlayerDecision.Cancel()),
            general0: "xushu",
            general1: "zhangchunhua");

        var xushu = engine.State.Player(0);
        var zhangchunhua = engine.State.Player(1);
        var trickCardId = engine.State.DrawPile.First(id =>
            CardCatalog.Get(engine.State.Card(id).DefinitionId).Category == CardCategory.Trick);
        var hpBefore = xushu.Hp;

        await engine.DealDamageAsync(
            sourceId: zhangchunhua.Id,
            targetId: xushu.Id,
            amount: 1,
            nature: DamageNature.Normal,
            causingCardId: trickCardId);

        // 绝情优先级(10)高于无言(5)：应将锦囊伤害转为体力流失，不被无言防止。
        Assert.Equal(hpBefore - 1, xushu.Hp);
        Assert.Contains(engine.State.Log, line => line.Contains("[绝情]"));
        Assert.DoesNotContain(engine.State.Log, line => line.Contains("[无言]"));
    }

    [Fact]
    public async Task ZhihengSkill_discards_hand_batch_atomically_and_fires_AfterCardsMoved()
    {
        var usedZhiheng = false;
        var agent0 = new ScriptedAgent(request =>
        {
            if (request is PlayPhaseRequest play)
            {
                if (!usedZhiheng)
                {
                    var zhiheng = play.Options.FirstOrDefault(o => o.SkillId == "制衡");
                    if (zhiheng is not null)
                    {
                        usedZhiheng = true;
                        return PlayerDecision.Option(zhiheng.Id);
                    }
                }

                return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
            }

            if (request is ChooseCardsRequest choose)
            {
                return PlayerDecision.Cards(choose.CandidateCardIds.Take(2).ToArray());
            }

            return PlayerDecision.Cancel();
        });

        var engine = CreateEngine(
            agent0,
            new ScriptedAgent(_ => PlayerDecision.Cancel()),
            general0: "sunquan",
            general1: "guanyu");

        var batchSizes = new List<int>();
        engine.State.Player(0).Skills.Add("监听制衡弃牌");
        engine.RegisterSkill(new DelegateTriggerSkill(
            "监听制衡弃牌",
            [GameEventType.AfterCardsMoved],
            ev =>
            {
                if (ev.FromZone == CardZone.Hand &&
                    ev.ToZone == CardZone.DiscardPile &&
                    ev.MoveReason == CardMoveReason.Discard &&
                    ev.CardIds is not null)
                {
                    batchSizes.Add(ev.CardIds.Count);
                }
            }));

        await engine.PlayTurnAsync();

        Assert.True(usedZhiheng);
        Assert.Contains(2, batchSizes);
        Assert.Equal(2, engine.State.Player(0).Hand.Count);
    }

    [Fact]
    public async Task Custom_ViewAsSkill_registered_on_engine_handles_play_phase_and_response_conversions()
    {
        var usedConvertedSlash = false;
        var dodgedWithConvertedJink = false;
        var agent0 = new ScriptedAgent(request =>
        {
            if (request is PlayPhaseRequest play)
            {
                if (!usedConvertedSlash)
                {
                    var converted = play.Options.FirstOrDefault(o => o.Variant == "test_club_slash");
                    if (converted is not null)
                    {
                        usedConvertedSlash = true;
                        return PlayerDecision.Option(converted.Id);
                    }
                }

                return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
            }

            if (request is ChooseCardsRequest choose)
            {
                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
            }

            return PlayerDecision.Cancel();
        });
        var agent1 = new ScriptedAgent(request =>
        {
            if (request is ChooseCardsRequest choose && choose.Prompt.Contains("闪"))
            {
                dodgedWithConvertedJink = true;
                return PlayerDecision.Cards(choose.CandidateCardIds.Take(1).ToArray());
            }

            return PlayerDecision.Cancel();
        });

        var engine = CreateEngine(agent0, agent1, general0: "sunquan", general1: "sunquan");
        var p0 = engine.State.Player(0);
        var p1 = engine.State.Player(1);
        p0.Skills.Clear();
        p1.Skills.Clear();
        p0.Skills.Add("测试化杀");
        p1.Skills.Add("测试化闪");
        engine.RegisterSkill(new TestClubToSlashViewAsSkill());
        engine.RegisterSkill(new TestAnyCardToJinkViewAsSkill());

        // Give P0 a Club non-slash card and P1 a non-jink card
        var clubNonSlash = engine.State.DrawPile.First(id =>
            engine.State.Card(id).Suit == Suit.Club &&
            engine.State.Card(id).DefinitionId is not ("sha" or "huosha" or "leisha"));
        engine.State.DrawPile.Remove(clubNonSlash);
        p0.Hand.Add(clubNonSlash);

        var nonJink = engine.State.DrawPile.First(id => engine.State.Card(id).DefinitionId != "shan");
        engine.State.DrawPile.Remove(nonJink);
        p1.Hand.Add(nonJink);
        var p1HpBefore = p1.Hp;

        await engine.PlayTurnAsync();

        Assert.True(usedConvertedSlash);
        Assert.True(dodgedWithConvertedJink);
        Assert.Equal(p1HpBefore, p1.Hp);
    }

    [Fact]
    public async Task Jiushi_and_Wuqian_active_skills_emit_atomic_turnover_and_mark_events()
    {
        var usedJiushi = false;
        var usedWuqian = false;
        var agent0 = new ScriptedAgent(request =>
        {
            if (request is PlayPhaseRequest play)
            {
                if (!usedJiushi && play.Options.FirstOrDefault(o => o.SkillId == "酒诗") is { } jiushi)
                {
                    usedJiushi = true;
                    return PlayerDecision.Option(jiushi.Id);
                }

                if (!usedWuqian && play.Options.FirstOrDefault(o => o.SkillId == "无前") is { } wuqian)
                {
                    usedWuqian = true;
                    return PlayerDecision.Option(wuqian.Id);
                }

                return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
            }

            if (request is ChooseOptionRequest opt)
            {
                return PlayerDecision.Option(opt.Options[0].Id);
            }

            if (request is ChooseCardsRequest choose)
            {
                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
            }

            return PlayerDecision.Cancel();
        });

        var engine = CreateEngine(agent0, new ScriptedAgent(_ => PlayerDecision.Cancel()), general0: "caozhi");
        var p0 = engine.State.Player(0);
        p0.Skills.Add("无前");
        p0.RageMarks = 3;

        var turnOverEvents = 0;
        var rageDelta = 0;
        p0.Skills.Add("监听原子事件");
        engine.RegisterSkill(new DelegateTriggerSkill(
            "监听原子事件",
            [GameEventType.AfterTurnOver, GameEventType.AfterMarkChanged],
            ev =>
            {
                if (ev.Type == GameEventType.AfterTurnOver && ev.Target?.Id == p0.Id)
                {
                    turnOverEvents++;
                }
                else if (ev.Type == GameEventType.AfterMarkChanged &&
                         ev.Target?.Id == p0.Id &&
                         ev.Mark == MarkKind.Rage)
                {
                    rageDelta += ev.Amount;
                }
            }));

        await engine.PlayTurnAsync();

        Assert.True(usedJiushi);
        Assert.True(usedWuqian);
        Assert.Equal(1, turnOverEvents);
        Assert.Equal(-2, rageDelta);
        Assert.Equal(1, p0.RageMarks);
        Assert.Contains("翻面", p0.Flags);
    }

    [Fact]
    public async Task Custom_phase_trigger_skill_registered_on_engine_modifies_draw_and_fires_in_finish_phase()
    {
        var agent0 = new ScriptedAgent(request => request is PlayPhaseRequest play
            ? PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id)
            : request is ChooseCardsRequest choose
                ? PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray())
                : PlayerDecision.Cancel());
        var engine = CreateEngine(agent0, new ScriptedAgent(_ => PlayerDecision.Cancel()));

        var p0 = engine.State.Player(0);
        p0.Skills.Clear();
        p0.Skills.Add("测试节律");
        var finishFired = false;
        engine.RegisterSkill(new DelegateTriggerSkill(
            "测试节律",
            [GameEventType.DrawPhase, GameEventType.FinishPhase],
            ev =>
            {
                if (!ReferenceEquals(ev.Target, p0))
                {
                    return;
                }

                if (ev.Type == GameEventType.DrawPhase)
                {
                    ev.Amount += 2;
                }
                else if (ev.Type == GameEventType.FinishPhase)
                {
                    finishFired = true;
                }
            }));

        await engine.PlayTurnAsync();

        Assert.Equal(4, p0.Hand.Count);
        Assert.True(finishFired);
    }

    [Fact]
    public async Task AfterDeath_TriggersWhenDead_priority_lets_Duanchang_clear_killer_Lianpo_before_it_triggers()
    {
        var setup = new GameSetup
        {
            Seed = 202606,
            Deck = ClassicDeck.CreateOlMilitaryStruggleDeck(),
            ShuffleDeck = false,
            InitialHandSize = 0,
            FixedIdentities = [Identity.Lord, Identity.Rebel, Identity.Renegade],
            Players =
            [
                new PlayerSetup("P0", "shensimayi"),
                new PlayerSetup("P1", "caiwenji"),
                new PlayerSetup("P2", "zhangfei"),
            ],
        };
        var engine = new GameEngine(setup, new Dictionary<int, IPlayerAgent>
        {
            [0] = new ScriptedAgent(_ => PlayerDecision.Cancel()),
            [1] = new ScriptedAgent(_ => PlayerDecision.Cancel()),
            [2] = new ScriptedAgent(_ => PlayerDecision.Cancel()),
        });

        var killer = engine.State.Player(0);
        var victim = engine.State.Player(1);
        victim.Hp = 1;

        await engine.DealDamageAsync(killer.Id, victim.Id, 1);

        Assert.False(victim.Alive);
        Assert.Empty(killer.Skills);
        Assert.DoesNotContain("连破", killer.Flags);
    }

    [Fact]
    public async Task Jushou_triggers_through_FinishPhase_and_emits_atomic_draw_and_turnover_events()
    {
        var agent0 = new ScriptedAgent(request =>
        {
            if (request is PlayPhaseRequest play)
            {
                return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
            }

            if (request is ChooseOptionRequest opt && opt.Options.Any(o => o.Id == "yes"))
            {
                return PlayerDecision.Option("yes");
            }

            if (request is ChooseCardsRequest choose)
            {
                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
            }

            return PlayerDecision.Cancel();
        });
        var engine = CreateEngine(agent0, new ScriptedAgent(_ => PlayerDecision.Cancel()), general0: "caoren");

        var events = new List<GameEventType>();
        var p0 = engine.State.Player(0);
        p0.Skills.Add("据守观察");
        engine.RegisterSkill(new DelegateTriggerSkill(
            "据守观察",
            [GameEventType.AfterTurnOver, GameEventType.FinishPhase],
            ev => events.Add(ev.Type)));

        await engine.PlayTurnAsync();

        Assert.Contains(GameEventType.FinishPhase, events);
        Assert.Contains(GameEventType.AfterTurnOver, events);
        Assert.Contains("翻面", p0.Flags);
        Assert.Equal(5, p0.Hand.Count); // 2 draw phase + 3 据守
    }

    [Fact]
    public async Task Luoying_and_Lianying_compose_via_AfterCardsMoved_priority_and_DrawCardsAction()
    {
        var agent = new ScriptedAgent(request => request is PlayPhaseRequest play
            ? PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id)
            : PlayerDecision.Cancel());

        var engine = CreateEngine(agent, agent, general0: "luxun", general1: "caozhi");
        var luxun = engine.State.Player(0);
        var caozhi = engine.State.Player(1);

        var clubCardId = engine.State.DrawPile.First(id => engine.State.Card(id).Suit == Suit.Club);
        engine.State.DrawPile.Remove(clubCardId);
        luxun.Hand.Add(clubCardId);

        var lianyingDrawObserved = 0;
        luxun.Skills.Add("观测摸牌");
        engine.RegisterSkill(new DelegateTriggerSkill(
            "观测摸牌",
            [GameEventType.BeforeDrawCards],
            ev =>
            {
                if (ev.Target?.Id == luxun.Id)
                {
                    lianyingDrawObserved++;
                }
            }));

        await engine.ExecuteAsync(MoveCardsAction.DiscardFromHand(luxun.Id, [clubCardId]));

        // 落英（Priority 10）先于连营（Priority 0）将梅花牌收入曹植手牌，且不留在弃牌堆。
        Assert.Contains(clubCardId, caozhi.Hand);
        Assert.DoesNotContain(clubCardId, engine.State.DiscardPile);
        // 连营通过 DrawCardsAction 摸 1 张牌，并触发标准 BeforeDrawCards 管线。
        Assert.Single(luxun.Hand);
        Assert.Equal(1, lianyingDrawObserved);
    }

    [Fact]
    public async Task Xiaoji_Tuntian_and_Shangshi_trigger_via_unified_event_pipeline()
    {
        var agent = new ScriptedAgent(request => request switch
        {
            PlayPhaseRequest play => PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id),
            ChooseOptionRequest opt when opt.Prompt.Contains("屯田") => PlayerDecision.Option("yes"),
            _ => PlayerDecision.Cancel(),
        });

        var engine = CreateEngine(agent, agent, general0: "sunshangxiang", general1: "dengai");
        var p0 = engine.State.Player(0);
        var p1 = engine.State.Player(1);

        // 1. 孙尚香装备失去走 MoveCardsAction -> AfterCardsMoved -> XiaojiSkill -> DrawCardsAction (+2 牌)
        var weaponId = engine.State.DrawPile.First(id =>
            CardCatalog.Get(engine.State.Card(id).DefinitionId).EquipSlot == EquipSlot.Weapon);
        engine.State.DrawPile.Remove(weaponId);
        p0.Equipment[EquipSlot.Weapon] = weaponId;

        var xiaojiDrawObserved = 0;
        p0.Skills.Add("观测枭姬摸牌");
        engine.RegisterSkill(new DelegateTriggerSkill(
            "观测枭姬摸牌",
            [GameEventType.BeforeDrawCards],
            ev =>
            {
                if (ev.Target?.Id == p0.Id && ev.Amount == 2)
                {
                    xiaojiDrawObserved++;
                }
            }));

        await engine.ExecuteAsync(MoveCardsAction.MoveToZone(
            [weaponId],
            fromZone: CardZone.Equipment,
            toZone: CardZone.DiscardPile,
            fromPlayerId: p0.Id,
            reason: CardMoveReason.Discard));

        Assert.Equal(2, p0.Hand.Count);
        Assert.Equal(1, xiaojiDrawObserved);

        // 2. 邓艾回合外失牌 -> AfterCardsMoved -> TuntianSkill 即时判定并置为“田”
        var nonHeartJudge = engine.State.DrawPile.First(id => engine.State.Card(id).Suit != Suit.Heart);
        engine.State.DrawPile.Remove(nonHeartJudge);
        engine.State.DrawPile.Insert(0, nonHeartJudge);
        var p1CardId = engine.State.DrawPile[1];
        engine.State.DrawPile.RemoveAt(1);
        p1.Hand.Add(p1CardId);
        Assert.Equal(0, p1.TuntianPending);
        await engine.ExecuteAsync(MoveCardsAction.DiscardFromHand(p1.Id, [p1CardId]));
        Assert.Equal(0, p1.TuntianPending);
        Assert.Single(p1.TianCards);
        Assert.Equal(nonHeartJudge, p1.TianCards[0]);

        // 3. 张春华【伤逝】通过 AfterLoseHp 事件触发 DrawCardsAction 补牌至已损体力值
        p1.Skills.Add("伤逝");
        p1.Hand.Clear();
        await engine.ExecuteAsync(new LoseHpAction(p1.Id, 2));
        Assert.Equal(2, p1.Hand.Count);
    }

    [Fact]
    public async Task Custom_combat_RuleModifierSkill_and_slash_events_work_without_engine_edits()
    {
        var observed = new List<GameEventType>();
        var playedSlash = false;
        var agent0 = new ScriptedAgent(request =>
        {
            if (request is PlayPhaseRequest play)
            {
                if (!playedSlash)
                {
                    var slash = play.Options.FirstOrDefault(o => o.Kind == PlayOptionKind.UseCard && o.CardName == "杀");
                    if (slash is not null)
                    {
                        playedSlash = true;
                        return PlayerDecision.Option(slash.Id);
                    }
                }

                return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
            }

            if (request is ChooseCardsRequest discard && !discard.AllowCancel)
            {
                return PlayerDecision.Cards(discard.CandidateCardIds.Take(discard.MinCount).ToArray());
            }

            return PlayerDecision.Cancel();
        });

        var jinkPromptMinCount = 0;
        var agent1 = new ScriptedAgent(request =>
        {
            if (request is ChooseCardsRequest cards && cards.Prompt.Contains("请打出"))
            {
                jinkPromptMinCount = cards.MinCount;
                return PlayerDecision.Cards(cards.CandidateCardIds.Take(cards.MinCount).ToArray());
            }

            return PlayerDecision.Cancel();
        });

        var engine = CreateEngine(agent0, agent1, general0: "guanyu", general1: "zhangfei");
        var p0 = engine.State.Player(0);
        var p1 = engine.State.Player(1);
        p0.Skills.Clear();
        p1.Skills.Clear();

        // 注册自定义双闪规则修正技与全套出杀事件观测技
        p0.Skills.Add("自定义重击");
        p0.Skills.Add("战斗观测");
        engine.RegisterSkill(new TestDoubleJinkAndNanmanImmuneSkill());
        engine.RegisterSkill(new DelegateTriggerSkill(
            "战斗观测",
            [
                GameEventType.SlashTargetConfirmed,
                GameEventType.SlashSpecified,
                GameEventType.JinkUsed,
                GameEventType.SlashDodged,
            ],
            ev => observed.Add(ev.Type)));

        var shaId = engine.State.DrawPile.First(id => engine.State.Card(id).DefinitionId == "sha");
        engine.State.DrawPile.Remove(shaId);
        p0.Hand.Add(shaId);

        var shanIds = engine.State.DrawPile.Where(id => engine.State.Card(id).DefinitionId == "shan").Take(2).ToArray();
        foreach (var shanId in shanIds)
        {
            engine.State.DrawPile.Remove(shanId);
            p1.Hand.Add(shanId);
        }

        await engine.PlayTurnAsync();

        // 自定义 RuleModifierSkill 要求目标打出 2 张闪，每张闪各自触发一次 JinkUsed，且全套出杀事件依次触发。
        Assert.Equal(2, jinkPromptMinCount);
        Assert.Equal(
            [
                GameEventType.SlashTargetConfirmed,
                GameEventType.SlashSpecified,
                GameEventType.JinkUsed,
                GameEventType.JinkUsed,
                GameEventType.SlashDodged,
            ],
            observed);
    }

    [Fact]
    public async Task Wumou_Jizhi_Kuanggu_and_Juejing_compose_atomic_actions_through_events()
    {
        var usedTrick = false;
        var agent0 = new ScriptedAgent(request =>
        {
            if (request is PlayPhaseRequest play)
            {
                if (!usedTrick)
                {
                    var wuzhong = play.Options.FirstOrDefault(o =>
                        o.Kind == PlayOptionKind.UseCard && o.CardName == "无中生有");
                    if (wuzhong is not null)
                    {
                        usedTrick = true;
                        return PlayerDecision.Option(wuzhong.Id);
                    }
                }

                return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
            }

            if (request is ChooseOptionRequest opt)
            {
                if (opt.Options.Any(o => o.Id == "mark"))
                {
                    return PlayerDecision.Option("mark");
                }

                if (opt.Options.Any(o => o.Id == "yes"))
                {
                    return PlayerDecision.Option("yes");
                }
            }

            if (request is ChooseCardsRequest discard && !discard.AllowCancel)
            {
                return PlayerDecision.Cards(discard.CandidateCardIds.Take(discard.MinCount).ToArray());
            }

            return PlayerDecision.Cancel();
        });

        var agent1 = new ScriptedAgent(request =>
        {
            if (request is ChooseCardsRequest cards && cards.Prompt.Contains("濒死"))
            {
                return PlayerDecision.Cards(cards.CandidateCardIds.Take(1).ToArray());
            }

            return PlayerDecision.Cancel();
        });

        var engine = CreateEngine(agent0, agent1, general0: "weiyan", general1: "shenzhaoyun");
        var p0 = engine.State.Player(0);
        var p1 = engine.State.Player(1);

        // 1. 无谋（ChangeMarkAction）+ 集智（DrawCardsAction）通过 TrickUsed 联动
        p0.Skills.Add("无谋");
        p0.Skills.Add("集智");
        p0.RageMarks = 1;
        var wuzhongId = engine.State.DrawPile.First(id => engine.State.Card(id).DefinitionId == "wuzhong");
        engine.State.DrawPile.Remove(wuzhongId);
        p0.Hand.Add(wuzhongId);

        var rageChangedObserved = 0;
        var recoverObserved = 0;
        p0.Skills.Add("观测动作");
        engine.RegisterSkill(new DelegateTriggerSkill(
            "观测动作",
            [GameEventType.AfterMarkChanged, GameEventType.AfterRecoverHp],
            ev =>
            {
                if (ev.Type == GameEventType.AfterMarkChanged && ev.Mark == MarkKind.Rage)
                {
                    rageChangedObserved++;
                }

                if (ev.Type == GameEventType.AfterRecoverHp && ev.Target?.Id == p0.Id)
                {
                    recoverObserved++;
                }
            }));

        await engine.PlayTurnAsync();
        Assert.Equal(0, p0.RageMarks);
        Assert.Equal(1, rageChangedObserved);

        // 2. 狂骨（DamageDealt -> RecoverHpAction）+ 绝境（DyingStart/DyingFinished -> DrawCardsAction）
        p0.Hp = 2;
        p1.Hp = 1;
        p1.Hand.Clear();
        var taoId = engine.State.DrawPile.First(id => engine.State.Card(id).DefinitionId == "tao");
        engine.State.DrawPile.Remove(taoId);
        p1.Hand.Add(taoId);

        await engine.DealDamageAsync(p0.Id, p1.Id, 1);

        // 魏延回复 1 点体力（2 -> 3），神赵云进入与脱离濒死各摸 1 张牌（消耗 1 桃，最终剩 2 张手牌）。
        Assert.Equal(3, p0.Hp);
        Assert.Equal(1, recoverObserved);
        Assert.Equal(1, p1.Hp);
        Assert.Equal(2, p1.Hand.Count);
    }

    [Fact]
    public async Task Custom_lord_response_and_ally_active_skill_work_without_engine_edits()
    {
        var usedAllySkill = false;
        var playedSlash = false;
        var agent0 = new ScriptedAgent(request =>
        {
            if (request is PlayPhaseRequest play)
            {
                if (!playedSlash)
                {
                    var slash = play.Options.FirstOrDefault(o => o.Kind == PlayOptionKind.UseCard && o.CardName == "杀");
                    if (slash is not null)
                    {
                        playedSlash = true;
                        return PlayerDecision.Option(slash.Id);
                    }
                }

                return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
            }

            if (request is ChooseCardsRequest discard && !discard.AllowCancel)
            {
                return PlayerDecision.Cards(discard.CandidateCardIds.Take(discard.MinCount).ToArray());
            }

            return PlayerDecision.Cancel();
        });
        var agent1 = new ScriptedAgent(request =>
        {
            if (request is PlayPhaseRequest play)
            {
                if (!usedAllySkill)
                {
                    var tribute = play.Options.FirstOrDefault(o => o.SkillId == "测试进贡");
                    if (tribute is not null)
                    {
                        usedAllySkill = true;
                        return PlayerDecision.Option(tribute.Id);
                    }
                }

                return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
            }

            if (request is ChooseCardsRequest discard && !discard.AllowCancel)
            {
                return PlayerDecision.Cards(discard.CandidateCardIds.Take(discard.MinCount).ToArray());
            }

            return PlayerDecision.Cancel();
        });

        var engine = CreateEngine(agent0, agent1, general0: "guanyu", general1: "zhangfei");
        var p0 = engine.State.Player(0);
        var p1 = engine.State.Player(1);
        p0.Skills.Clear();
        p1.Skills.Clear();

        // P0 拥有自定义他方主动技“测试进贡”，P1 拥有自定义出闪请求拦截技“测试自动闪”
        p0.Skills.Add("测试进贡");
        p1.Skills.Add("测试自动闪");
        engine.RegisterSkill(new TestAllyTributeActiveSkill());
        engine.RegisterSkill(new DelegateTriggerSkill(
            "测试自动闪",
            [GameEventType.JinkRequested],
            ev =>
            {
                if (ReferenceEquals(ev.Target, p1))
                {
                    ev.Cancel = true;
                }
            }));

        var shaId = engine.State.DrawPile.First(id => engine.State.Card(id).DefinitionId == "sha");
        engine.State.DrawPile.Remove(shaId);
        p0.Hand.Add(shaId);
        var p1HpBefore = p1.Hp;

        // P0 回合对无手牌的 P1 出杀，被 P1 的 JinkRequested 技能自动抵消
        await engine.PlayTurnAsync();
        Assert.True(playedSlash);
        Assert.Equal(p1HpBefore, p1.Hp);

        // P1 回合获得来自 P0 的“测试进贡”选项并将 1 张手牌交给 P0
        var p0HandBeforeTribute = p0.Hand.Count;
        await engine.PlayTurnAsync();
        Assert.True(usedAllySkill);
        Assert.Equal(p0HandBeforeTribute + 1, p0.Hand.Count);
    }

    [Fact]
    public async Task Huangtian_Songwei_and_Jiuyuan_compose_atomic_actions_and_events()
    {
        var usedHuangtian = false;
        var agent0 = new ScriptedAgent(request =>
        {
            if (request is PlayPhaseRequest play)
            {
                return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
            }

            if (request is ChooseCardsRequest discard && !discard.AllowCancel)
            {
                return PlayerDecision.Cards(discard.CandidateCardIds.Take(discard.MinCount).ToArray());
            }

            return PlayerDecision.Cancel();
        });
        var agent1 = new ScriptedAgent(request =>
        {
            if (request is PlayPhaseRequest play)
            {
                if (!usedHuangtian)
                {
                    var huangtian = play.Options.FirstOrDefault(o => o.SkillId == "黄天");
                    if (huangtian is not null)
                    {
                        usedHuangtian = true;
                        return PlayerDecision.Option(huangtian.Id);
                    }
                }

                return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
            }

            if (request is ChooseCardsRequest cards)
            {
                return PlayerDecision.Cards(cards.CandidateCardIds.Take(cards.MinCount).ToArray());
            }

            if (request is ChooseOptionRequest opt && opt.Options.Any(o => o.Id == "yes"))
            {
                return PlayerDecision.Option("yes");
            }

            return PlayerDecision.Cancel();
        });

        // 1. 张角（主公·黄天）+ 吕布（群）：黄天走 MoveCardsAction.GiveCards 触发 AfterCardsMoved
        var engine = CreateEngine(agent0, agent1, general0: "zhangjiao", general1: "lvbu");
        var zhangjiao = engine.State.Player(0);
        var lvbu = engine.State.Player(1);

        var huangtianMoves = 0;
        zhangjiao.Skills.Add("观测黄天");
        engine.RegisterSkill(new DelegateTriggerSkill(
            "观测黄天",
            [GameEventType.AfterCardsMoved],
            ev =>
            {
                if (ev.Source?.Id == lvbu.Id && ev.Target?.Id == zhangjiao.Id && ev.MoveReason == CardMoveReason.Give)
                {
                    huangtianMoves++;
                }
            }));

        var shanId = engine.State.DrawPile.First(id => engine.State.Card(id).DefinitionId == "shan");
        engine.State.DrawPile.Remove(shanId);
        lvbu.Hand.Add(shanId);
        engine.State.CurrentPlayerId = lvbu.Id;
        await engine.PlayTurnAsync();

        Assert.True(usedHuangtian);
        Assert.Equal(1, huangtianMoves);
        Assert.Contains(shanId, zhangjiao.Hand);

        // 2. 孙权（主公·救援）+ 周瑜（吴）：救援通过 DyingPeachUsed 将回血量增至 2
        var wuEngine = CreateEngine(
            new ScriptedAgent(_ => PlayerDecision.Cancel()),
            new ScriptedAgent(req => req is ChooseCardsRequest cards && cards.Prompt.Contains("濒死")
                ? PlayerDecision.Cards(cards.CandidateCardIds.Take(1).ToArray())
                : PlayerDecision.Cancel()),
            general0: "sunquan",
            general1: "zhouyu");
        var sunquan = wuEngine.State.Player(0);
        var zhouyu = wuEngine.State.Player(1);
        sunquan.Hp = 1;
        var taoId = wuEngine.State.DrawPile.First(id => wuEngine.State.Card(id).DefinitionId == "tao");
        wuEngine.State.DrawPile.Remove(taoId);
        zhouyu.Hand.Add(taoId);

        await wuEngine.DealDamageAsync(zhouyu.Id, sunquan.Id, 1);
        Assert.Equal(2, sunquan.Hp);
    }

    [Fact]
    public async Task Custom_special_rule_modifier_and_multi_card_view_as_work_without_engine_edits()
    {
        var usedMultiViewAs = false;
        var usedConvertedPeach = false;
        var agent0 = new ScriptedAgent(request =>
        {
            if (request is PlayPhaseRequest play)
            {
                if (!usedConvertedPeach)
                {
                    var peach = play.Options.FirstOrDefault(o =>
                        o.Kind == PlayOptionKind.UseCard &&
                        o.CardName == "桃" &&
                        string.IsNullOrEmpty(o.Variant));
                    if (peach is not null)
                    {
                        usedConvertedPeach = true;
                        return PlayerDecision.Option(peach.Id);
                    }
                }

                if (!usedMultiViewAs)
                {
                    var multi = play.Options.FirstOrDefault(o => o.Variant == "test_double_draw");
                    if (multi is not null)
                    {
                        usedMultiViewAs = true;
                        return PlayerDecision.Option(multi.Id);
                    }
                }

                return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
            }

            if (request is ChooseCardsRequest cards)
            {
                return PlayerDecision.Cards(cards.CandidateCardIds.Take(cards.MinCount).ToArray());
            }

            return PlayerDecision.Cancel();
        });
        var agent1 = new ScriptedAgent(_ => PlayerDecision.Cancel());

        var engine = CreateEngine(agent0, agent1, general0: "zhangfei", general1: "guanyu");
        var p0 = engine.State.Player(0);
        var p1 = engine.State.Player(1);

        p0.Skills.Add("测试规则改写");
        p0.Skills.Add("测试双牌重铸");
        engine.RegisterSkill(new TestSpecialRuleModifierSkill());
        engine.RegisterSkill(new TestMultiCardDrawViewAsSkill());

        // 1. Custom ModifySuit: Club judgment card is treated as Heart, so 乐不思蜀 does not skip play phase
        var lebuId = engine.State.DrawPile.First(id => engine.State.Card(id).DefinitionId == "lebu");
        engine.State.DrawPile.Remove(lebuId);
        p0.JudgmentArea.Add(lebuId);
        var clubJudgeId = engine.State.DrawPile.First(id => engine.State.Card(id).Suit == Suit.Club);
        engine.State.DrawPile.Remove(clubJudgeId);
        engine.State.DrawPile.Insert(0, clubJudgeId);

        // 2. Custom ModifyCardDefinitionId: 闪 is treated as 桃 during play phase
        p0.Hp = p0.MaxHp - 1;
        var shanId = engine.State.DrawPile.First(id => engine.State.Card(id).DefinitionId == "shan");
        engine.State.DrawPile.Remove(shanId);
        p0.Hand.Add(shanId);

        // 3. Custom multi-card ViewAsSkill executes during play phase
        var c1 = engine.State.DrawPile.First(id => id != clubJudgeId);
        engine.State.DrawPile.Remove(c1);
        var c2 = engine.State.DrawPile.First(id => id != clubJudgeId);
        engine.State.DrawPile.Remove(c2);
        p0.Hand.Add(c1);
        p0.Hand.Add(c2);

        await engine.PlayTurnAsync();

        Assert.True(usedConvertedPeach);
        Assert.Equal(p0.MaxHp, p0.Hp);
        Assert.True(usedMultiViewAs);
        Assert.Contains(c1, engine.State.DiscardPile);
        Assert.Contains(c2, engine.State.DiscardPile);

        // 4. Custom ProhibitsDyingRescue blocks p0 from saving p1 even when holding 桃
        var taoId = engine.State.DrawPile.First(id => engine.State.Card(id).DefinitionId == "tao");
        engine.State.DrawPile.Remove(taoId);
        p0.Hand.Add(taoId);
        p1.Hp = 1;
        await engine.DealDamageAsync(p0.Id, p1.Id, 1);
        Assert.False(p1.Alive);
    }

    [Fact]
    public async Task Special_rule_skills_flow_through_modular_pipeline()
    {
        // 1. 左慈·化身 fires via GameStart event during engine construction
        var zuociEngine = CreateEngine(
            new ScriptedAgent(_ => PlayerDecision.Cancel()),
            new ScriptedAgent(_ => PlayerDecision.Cancel()),
            general0: "zuoci",
            general1: "guanyu");
        var zuoci = zuociEngine.State.Player(0);
        Assert.Equal(2, zuoci.HuashenGenerals.Count);
        Assert.NotNull(zuoci.ActiveHuashenSkill);
        Assert.Contains(zuoci.ActiveHuashenSkill!, zuoci.Skills);
        Assert.Contains(zuociEngine.State.Log, line => line.Contains("uses [化身] at game start"));

        // 2. 袁绍·乱击 executes via LuanjiSkill multi-card ViewAsSkill
        var usedLuanji = false;
        var yuanshaoEngine = CreateEngine(
            new ScriptedAgent(request =>
            {
                if (request is PlayPhaseRequest play)
                {
                    if (!usedLuanji)
                    {
                        var luanji = play.Options.FirstOrDefault(o => o.Variant == "luanji");
                        if (luanji is not null)
                        {
                            usedLuanji = true;
                            return PlayerDecision.Option(luanji.Id);
                        }
                    }

                    return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
                }

                if (request is ChooseCardsRequest cards)
                {
                    return PlayerDecision.Cards(cards.CandidateCardIds.Take(cards.MinCount).ToArray());
                }

                return PlayerDecision.Cancel();
            }),
            new ScriptedAgent(_ => PlayerDecision.Cancel()),
            general0: "yuanshao",
            general1: "zhangfei");
        var yuanshao = yuanshaoEngine.State.Player(0);
        var zhangfei = yuanshaoEngine.State.Player(1);
        var spadeCards = yuanshaoEngine.State.DrawPile
            .Where(id => yuanshaoEngine.State.Card(id).Suit == Suit.Spade)
            .Take(2)
            .ToArray();
        foreach (var id in spadeCards)
        {
            yuanshaoEngine.State.DrawPile.Remove(id);
            yuanshao.Hand.Add(id);
        }

        var hpBefore = zhangfei.Hp;
        await yuanshaoEngine.PlayTurnAsync();

        Assert.True(usedLuanji);
        Assert.Equal(hpBefore - 1, zhangfei.Hp);
        Assert.Contains(yuanshaoEngine.State.Log, line => line.Contains("uses [乱击]"));

        // 3. 高顺·禁酒 treats 酒 as 杀 via JinjiuSkill in play phase
        var usedJiuAsSlash = false;
        var gaoshunEngine = CreateEngine(
            new ScriptedAgent(request =>
            {
                if (request is PlayPhaseRequest play)
                {
                    if (!usedJiuAsSlash)
                    {
                        var slashOpt = play.Options.FirstOrDefault(o =>
                            o.Kind == PlayOptionKind.UseCard &&
                            o.CardName == "杀" &&
                            o.TargetIds.Contains(1));
                        if (slashOpt is not null)
                        {
                            usedJiuAsSlash = true;
                            return PlayerDecision.Option(slashOpt.Id);
                        }
                    }

                    return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
                }

                if (request is ChooseCardsRequest cards)
                {
                    return PlayerDecision.Cards(cards.CandidateCardIds.Take(cards.MinCount).ToArray());
                }

                return PlayerDecision.Cancel();
            }),
            new ScriptedAgent(_ => PlayerDecision.Cancel()),
            general0: "gaoshun",
            general1: "xiaoqiao");
        var gaoshun = gaoshunEngine.State.Player(0);
        var xiaoqiao = gaoshunEngine.State.Player(1);
        var jiuId = gaoshunEngine.State.DrawPile.First(id => gaoshunEngine.State.Card(id).DefinitionId == "jiu");
        gaoshunEngine.State.DrawPile.Remove(jiuId);
        gaoshun.Hand.Add(jiuId);
        var xqHpBefore = xiaoqiao.Hp;

        await gaoshunEngine.PlayTurnAsync();

        Assert.True(usedJiuAsSlash);
        Assert.Equal(xqHpBefore - 1, xiaoqiao.Hp);
    }

    [Fact]
    public async Task JilueSkill_is_ActiveSkill_and_spends_Ren_via_atomic_actions_for_Zhiheng_and_Wansha()
    {
        Assert.IsAssignableFrom<ActiveSkill>(SkillRegistry.Find("极略"));

        var usedZhiheng = false;
        var usedWansha = false;
        var agent0 = new ScriptedAgent(request =>
        {
            if (request is PlayPhaseRequest play)
            {
                if (!usedZhiheng && play.Options.FirstOrDefault(o => o.SkillId == "极略·制衡") is { } zh)
                {
                    usedZhiheng = true;
                    return PlayerDecision.Option(zh.Id);
                }

                if (!usedWansha && play.Options.FirstOrDefault(o => o.SkillId == "极略·完杀") is { } ws)
                {
                    usedWansha = true;
                    return PlayerDecision.Option(ws.Id);
                }

                return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
            }

            if (request is ChooseCardsRequest choose)
            {
                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
            }

            return PlayerDecision.Cancel();
        });

        var engine = CreateEngine(agent0, new ScriptedAgent(_ => PlayerDecision.Cancel()), general0: "shensimayi");
        var p0 = engine.State.Player(0);
        p0.Skills.Add("极略");
        p0.RenMarks = 3;

        var renSpent = 0;
        var discardBatches = 0;
        p0.Skills.Add("极略事件监听");
        engine.RegisterSkill(new DelegateTriggerSkill(
            "极略事件监听",
            [GameEventType.AfterMarkChanged, GameEventType.AfterCardsMoved],
            ev =>
            {
                if (ev.Type == GameEventType.AfterMarkChanged &&
                    ev.Target?.Id == p0.Id &&
                    ev.Mark == MarkKind.Ren &&
                    ev.Amount < 0)
                {
                    renSpent += -ev.Amount;
                }
                else if (ev.Type == GameEventType.AfterCardsMoved &&
                         ev.Source?.Id == p0.Id &&
                         ev.MoveReason == CardMoveReason.Discard)
                {
                    discardBatches++;
                }
            }));

        await engine.PlayTurnAsync();

        Assert.True(usedZhiheng);
        Assert.True(usedWansha);
        Assert.Equal(2, renSpent);
        Assert.True(discardBatches >= 1);
    }

    [Fact]
    public async Task PhaseStart_and_TurnEnd_events_allow_custom_phase_skip_and_extra_turn_without_engine_changes()
    {
        var playPhaseEntered = false;
        var agent0 = new ScriptedAgent(request =>
        {
            if (request is PlayPhaseRequest play)
            {
                playPhaseEntered = true;
                return PlayerDecision.Option(play.Options.First(o => o.Kind == PlayOptionKind.EndPhase).Id);
            }

            if (request is ChooseCardsRequest choose)
            {
                return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
            }

            return PlayerDecision.Cancel();
        });

        var setup = new GameSetup
        {
            Seed = 202612,
            Deck = ClassicDeck.CreateOlMilitaryStruggleDeck(),
            ShuffleDeck = false,
            InitialHandSize = 2,
            FixedIdentities = [Identity.Lord, Identity.Rebel],
            Players =
            [
                new PlayerSetup("P0", "shenlvbu"),
                new PlayerSetup("P1", "shenzhugeliang"),
            ],
        };
        var engine = new GameEngine(setup, new Dictionary<int, IPlayerAgent>
        {
            [0] = agent0,
            [1] = new ScriptedAgent(_ => PlayerDecision.Cancel()),
        });

        // Verify GameStart (狂暴) and InitialHandsDealt (七星) fired via event pipeline.
        Assert.Equal(2, engine.State.Player(0).RageMarks);
        Assert.Equal(7, engine.State.Player(1).StarCards.Count);

        var p0 = engine.State.Player(0);
        p0.Skills.Add("测试跳过与连动");
        var grantedExtraTurn = false;
        engine.RegisterSkill(new DelegateTriggerSkill(
            "测试跳过与连动",
            [GameEventType.PlayPhaseStart, GameEventType.TurnEnd],
            ev =>
            {
                if (ev.Type == GameEventType.PlayPhaseStart && ReferenceEquals(ev.Target, p0))
                {
                    ev.Cancel = true;
                }
                else if (ev.Type == GameEventType.TurnEnd && !grantedExtraTurn)
                {
                    grantedExtraTurn = true;
                    ev.ExtraTurnPlayer = p0;
                }
            }));

        await engine.PlayTurnAsync();

        Assert.False(playPhaseEntered);
        Assert.True(grantedExtraTurn);
        Assert.Equal(p0.Id, engine.State.CurrentPlayerId);
    }

    private sealed class TestSpecialRuleModifierSkill : RuleModifierSkill
    {
        public override string Name => "测试规则改写";

        public override Suit? ModifySuit(GameState state, PlayerState owner, Suit suit) =>
            suit == Suit.Club ? Suit.Heart : null;

        public override string? ModifyCardDefinitionId(
            GameState state,
            PlayerState owner,
            CardInstance card,
            string definitionId) =>
            definitionId == "shan" ? "tao" : null;

        public override string? GetVirtualArmorDefinitionId(GameState state, PlayerState owner) =>
            "renwang";

        public override bool ProhibitsDyingRescue(
            GameState state,
            PlayerState owner,
            PlayerState dying,
            PlayerState rescuer) =>
            dying.Id != rescuer.Id;
    }

    private sealed class TestMultiCardDrawViewAsSkill : ViewAsSkill
    {
        public override string Name => "测试双牌重铸";
        public override string Variant => "test_double_draw";

        public override void AddMultiCardPlayPhaseOptions(
            GameEngine engine,
            List<PlayOption> options,
            PlayerState owner)
        {
            if (owner.Hand.Count >= 2 && !owner.UsedSkillsThisTurn.Contains(Name))
            {
                options.Add(new PlayOption
                {
                    Id = $"card:{owner.Hand[0]}:extra:{owner.Hand[1]}:{Variant}",
                    Kind = PlayOptionKind.UseCard,
                    CardId = owner.Hand[0],
                    ExtraCardIds = [owner.Hand[1]],
                    Variant = Variant,
                    CardName = "无中生有",
                    Label = "测试双牌重铸：弃两张牌摸一张牌",
                });
            }
        }

        public override async Task<bool> TryExecuteMultiCardPlayAsync(
            GameEngine engine,
            PlayerState owner,
            PlayOption option,
            CancellationToken cancellationToken)
        {
            if (option.CardId is not { } firstId || option.ExtraCardIds.Count != 1)
            {
                return false;
            }

            owner.UsedSkillsThisTurn.Add(Name);
            await engine.ExecuteAsync(
                MoveCardsAction.DiscardFromHand(owner.Id, [firstId, option.ExtraCardIds[0]]),
                cancellationToken);
            await engine.ExecuteAsync(new DrawCardsAction(owner.Id, 1, owner.Id), cancellationToken);
            return true;
        }
    }

    private sealed class TestAllyTributeActiveSkill : ActiveSkill
    {
        public override string Name => "测试进贡";

        public override bool CanUse(GameEngine engine, PlayerState owner) => false;

        public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
            "测试进贡：将一张手牌交给主公";

        public override void AddPlayOptionsForOtherPlayer(
            GameEngine engine,
            List<PlayOption> options,
            PlayerState owner,
            PlayerState actor)
        {
            if (owner.Alive && actor.Hand.Count > 0 && !actor.UsedSkillsThisTurn.Contains(Name))
            {
                options.Add(new PlayOption
                {
                    Id = $"skill:{Name}",
                    Kind = PlayOptionKind.UseSkill,
                    SkillId = Name,
                    Label = GetPlayOptionLabel(engine, owner),
                });
            }
        }

        public override async Task ExecuteAsync(
            GameEngine engine,
            PlayerState actor,
            CancellationToken cancellationToken)
        {
            var lord = engine.State.Lord;
            if (!lord.Alive || actor.Hand.Count == 0)
            {
                return;
            }

            actor.UsedSkillsThisTurn.Add(Name);
            await engine.ExecuteAsync(
                MoveCardsAction.GiveCards(actor.Id, lord.Id, [actor.Hand[0]]),
                cancellationToken);
        }
    }

    private sealed class TestDoubleJinkAndNanmanImmuneSkill : RuleModifierSkill
    {
        public override string Name => "自定义重击";

        public override int GetRequiredJinksForSlash(
            GameState state,
            PlayerState owner,
            PlayerState source,
            PlayerState target) =>
            ReferenceEquals(owner, source) ? 2 : 1;

        public override bool IsImmuneToAoe(GameState state, PlayerState owner, string aoeDefinitionId) =>
            aoeDefinitionId == "nanman";
    }

    private sealed class TestClubToSlashViewAsSkill : ViewAsSkill
    {
        public override string Name => "测试化杀";
        public override string Variant => "test_club_slash";

        public override void AddPlayPhaseOptions(
            GameEngine engine,
            List<PlayOption> options,
            PlayerState owner,
            int cardId,
            CardInstance physicalCard,
            CardDefinition definition)
        {
            if (physicalCard.Suit != Suit.Club ||
                definition.Id is "sha" or "huosha" or "leisha" ||
                engine.State.ShaUsesThisPlayPhase >= 1)
            {
                return;
            }

            foreach (var target in engine.State.AlivePlayers.Where(candidate => candidate.Id != owner.Id))
            {
                options.Add(new PlayOption
                {
                    Id = $"card:{cardId}:targets:{target.Id}:{Variant}",
                    Kind = PlayOptionKind.UseCard,
                    CardId = cardId,
                    TargetIds = [target.Id],
                    Variant = Variant,
                    CardName = "杀",
                    Label = $"测试化杀：将梅花牌当【杀】对 {target.Name} 使用",
                });
            }
        }

        public override CardDefinition? ResolvePlayPhaseConversion(
            GameEngine engine,
            PlayerState owner,
            int cardId,
            CardInstance physicalCard,
            CardDefinition originalDefinition) =>
            physicalCard.Suit == Suit.Club ? CardCatalog.Get("sha") : null;
    }

    private sealed class TestAnyCardToJinkViewAsSkill : ViewAsSkill
    {
        public override string Name => "测试化闪";
        public override string Variant => "test_any_jink";

        public override bool CanConvertForResponse(
            GameEngine engine,
            PlayerState owner,
            CardInstance physicalCard,
            string responseCardId) => responseCardId == "shan";
    }

    private sealed class TestBurnBloodActiveSkill : ActiveSkill
    {
        public override string Name => "燃血";

        public override bool CanUse(GameEngine engine, PlayerState owner) =>
            owner.Alive && !owner.UsedSkillsThisTurn.Contains(Name);

        public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
            "燃血：失去 1 点体力，摸三张牌";

        public override async Task ExecuteAsync(
            GameEngine engine,
            PlayerState owner,
            CancellationToken cancellationToken)
        {
            owner.UsedSkillsThisTurn.Add(Name);
            await engine.ExecuteAsync(new LoseHpAction(owner.Id, 1), cancellationToken);
            if (owner.Alive)
            {
                await engine.ExecuteAsync(new DrawCardsAction(owner.Id, 3, owner.Id), cancellationToken);
            }
        }
    }

    private sealed class TestHandLimitAndSlashModifierSkill : RuleModifierSkill
    {
        public override string Name => "测试扩库";

        public override int GetMaxHandCardsModifier(GameState state, PlayerState owner) => 3;

        public override bool IgnoresSlashLimit(GameState state, PlayerState owner) => true;
    }

    private sealed class TestSlashShieldModifierSkill : RuleModifierSkill
    {
        public override string Name => "测试护盾";

        public override bool ProhibitsTarget(
            GameState state,
            PlayerState owner,
            PlayerState user,
            CardDefinition cardDefinition,
            Suit? cardSuit) => cardDefinition.Id == "sha";
    }

    private sealed class DelegateTriggerSkill(
        string name,
        IReadOnlyCollection<GameEventType> events,
        Action<GameEvent> onTrigger) : Skill
    {
        public override string Name { get; } = name;

        public override IReadOnlyCollection<GameEventType> TriggerEvents { get; } = events;

        public override Task TriggerAsync(
            GameEngine engine,
            PlayerState owner,
            GameEvent gameEvent,
            CancellationToken cancellationToken)
        {
            onTrigger(gameEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class ScriptedAgent(Func<DecisionRequest, PlayerDecision> handler) : IPlayerAgent
    {
        public ValueTask<PlayerDecision> DecideAsync(
            DecisionRequest request,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(handler(request));
    }
}
