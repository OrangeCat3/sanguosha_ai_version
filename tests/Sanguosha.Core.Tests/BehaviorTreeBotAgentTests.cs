using Sanguosha.Core.Ai;
using Sanguosha.Core.Ai.Modes;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;
using Sanguosha.Core.Net;

namespace Sanguosha.Core.Tests;

public class BehaviorTreeBotAgentTests
{
    private static readonly Identity[] FiveIdentities =
    [
        Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Rebel, Identity.Renegade,
    ];

    private static List<string> TopFor(params string[] p0Hand)
    {
        var list = p0Hand.ToList();
        while (list.Count < 20)
        {
            list.Add("shan");
        }

        // 牌堆顶接下来的摸牌
        list.AddRange(["sha", "shan", "sha", "shan", "sha", "shan", "tao", "shan", "sha", "shan"]);
        return list;
    }

    private static (GameFixture Fixture, Dictionary<int, BehaviorTreeBotAgent> Bots) NewBotScenario(
        IReadOnlyList<string> topCards,
        IReadOnlyList<string> generalIds)
    {
        var bots = new Dictionary<int, BehaviorTreeBotAgent>();
        var deck = TestDecks.FromDefinitions(topCards.Concat(Enumerable.Repeat("shan", 80)).ToArray());
        var fixture = TestGames.NewGame(
            players: generalIds.Count,
            deck: deck,
            identities: generalIds.Count == 5 ? FiveIdentities : null,
            shuffleDeck: false,
            generalIds: generalIds,
            agentFactory: seat =>
            {
                var bot = new BehaviorTreeBotAgent();
                bots[seat] = bot;
                return bot;
            });

        BehaviorTreeBotAgent.BindAll(bots.Values, fixture.Engine);
        return (fixture, bots);
    }

    [Fact]
    public async Task SunQuan_bot_uses_Zhiheng_and_keeps_core_cards()
    {
        // P0 孙权起手：桃(1), 无懈可击(2), 闪电(3), 借刀杀人(4)
        var (fixture, _) = NewBotScenario(
            TopFor("tao", "wuxie", "shandian", "jiedao"),
            ["sunquan", "liubei", "caocao", "guanyu", "diaochan"]);

        var state = fixture.Engine.State;
        await fixture.Engine.PlayTurnAsync();

        // 孙权应当发动制衡（记录在日志中）
        Assert.Contains(state.Log, line => line.Contains("Player 0 uses [制衡]", StringComparison.Ordinal));
        // 核心牌【桃】与【无懈可击】应被保留在手牌中，而非被制衡丢掉
        Assert.Contains(1, state.Player(0).Hand);
        Assert.Contains(2, state.Player(0).Hand);
        // 低价值牌【闪电】应被制衡换掉
        Assert.DoesNotContain(3, state.Player(0).Hand);
    }

    [Fact]
    public async Task HuangGai_bot_uses_Kurou_safely_and_never_suicides()
    {
        // P0 黄盖 4 血起手全是闪（无桃）
        var (fixture, _) = NewBotScenario(
            TopFor("shan", "shan", "shan", "shan"),
            ["huanggai", "sunquan", "liubei", "caocao", "diaochan"]);

        var state = fixture.Engine.State;
        await fixture.Engine.PlayTurnAsync();

        var huanggai = state.Player(0);
        // 应该发动过苦肉过牌，且保留安全血线（>=2），绝不自杀
        Assert.Contains(state.Log, line => line.Contains("Player 0 uses [苦肉]", StringComparison.Ordinal));
        Assert.True(huanggai.Alive);
        Assert.True(huanggai.Hp >= 2, $"Expected safe HP >= 2, got {huanggai.Hp}");
    }

    [Fact]
    public async Task HuaTuo_bot_uses_Qingnang_on_wounded_ally_not_enemy()
    {
        // P0 主公刘备(受伤)，P1 忠臣华佗，P2 反贼曹操(受伤且公开反贼身份)
        var (fixture, _) = NewBotScenario(
            TopFor("shan", "shan", "shan", "shan"),
            ["liubei", "huatuo", "caocao", "guanyu", "diaochan"]);

        var state = fixture.Engine.State;
        state.Player(0).Hp = 2; // 主公受伤
        state.Player(2).Hp = 1; // 反贼受伤
        state.Player(2).IdentityRevealed = true;

        // 推进 P0 回合后轮到 P1 华佗
        await fixture.Engine.PlayTurnAsync();
        var lordHpBeforeHuatuo = state.Player(0).Hp;
        var rebelHpBeforeHuatuo = state.Player(2).Hp;

        await fixture.Engine.PlayTurnAsync();

        Assert.Contains(state.Log, line => line.Contains("Player 1 uses [青囊] on player 0", StringComparison.Ordinal));
        Assert.True(state.Player(0).Hp >= lordHpBeforeHuatuo);
        Assert.Equal(rebelHpBeforeHuatuo, state.Player(2).Hp);
    }

    [Fact]
    public async Task Reaction_dying_rescue_saves_ally_and_refuses_enemy()
    {
        var bot = new BehaviorTreeBotAgent();
        var view = new GameView
        {
            ViewerPlayerId = 1,
            TurnNumber = 1,
            CurrentPlayerId = 0,
            Hand =
            [
                new CardView { CardId = 10, DefinitionId = "tao", Name = "桃", Suit = (int)Suit.Heart, Rank = 4 },
            ],
            Players =
            [
                new PlayerView { Id = 0, Name = "主公曹操", GeneralId = "caocao", Hp = 0, MaxHp = 5, Alive = true, IsLord = true, Identity = "Lord" },
                new PlayerView { Id = 1, Name = "忠臣孙权", GeneralId = "sunquan", Hp = 4, MaxHp = 4, Alive = true, Identity = "Loyalist" },
                new PlayerView { Id = 2, Name = "反贼吕布", GeneralId = "lvbu", Hp = 0, MaxHp = 4, Alive = true, Identity = "Rebel" },
            ],
            KnownCards = new Dictionary<int, CardView>
            {
                [10] = new() { CardId = 10, DefinitionId = "tao", Name = "桃", Suit = (int)Suit.Heart, Rank = 4 },
            },
        };
        bot.BindViewProvider(_ => view);

        var rescueLord = await bot.DecideAsync(new ChooseCardsRequest
        {
            PlayerId = 1,
            Prompt = "主公曹操 处于濒死状态（体力 0），是否使用一张【桃】或【酒】？",
            CandidateCardIds = [10],
            MinCount = 1,
            MaxCount = 1,
            AllowCancel = true,
        });
        Assert.False(rescueLord.Canceled);
        Assert.Equal([10], rescueLord.CardIds);

        var ignoreRebel = await bot.DecideAsync(new ChooseCardsRequest
        {
            PlayerId = 1,
            Prompt = "反贼吕布 处于濒死状态（体力 0），是否使用一张【桃】或【酒】？",
            CandidateCardIds = [10],
            MinCount = 1,
            MaxCount = 1,
            AllowCancel = true,
        });
        Assert.True(ignoreRebel.Canceled);
    }

    [Fact]
    public async Task Reaction_nullification_protects_ally_from_Lebu_and_ignores_enemy_Lebu()
    {
        var bot = new BehaviorTreeBotAgent();
        var view = new GameView
        {
            ViewerPlayerId = 1,
            TurnNumber = 2,
            CurrentPlayerId = 2,
            Hand =
            [
                new CardView { CardId = 20, DefinitionId = "wuxie", Name = "无懈可击", Suit = (int)Suit.Spade, Rank = 11 },
            ],
            Players =
            [
                new PlayerView { Id = 0, Name = "主公刘备", GeneralId = "liubei", Hp = 4, MaxHp = 5, Alive = true, IsLord = true, Identity = "Lord" },
                new PlayerView { Id = 1, Name = "忠臣诸葛亮", GeneralId = "zhugeliang", Hp = 3, MaxHp = 3, Alive = true, Identity = "Loyalist" },
                new PlayerView { Id = 2, Name = "反贼张辽", GeneralId = "zhangliao", Hp = 4, MaxHp = 4, Alive = true, Identity = "Rebel" },
            ],
            KnownCards = new Dictionary<int, CardView>
            {
                [20] = new() { CardId = 20, DefinitionId = "wuxie", Name = "无懈可击", Suit = (int)Suit.Spade, Rank = 11 },
            },
        };
        bot.BindViewProvider(_ => view);

        var nullifyAllyLebu = await bot.DecideAsync(new ChooseCardsRequest
        {
            PlayerId = 1,
            Prompt = "是否使用【无懈可击】抵消【乐不思蜀】对 主公刘备 的效果？",
            CandidateCardIds = [20],
            MinCount = 1,
            MaxCount = 1,
            AllowCancel = true,
        });
        Assert.False(nullifyAllyLebu.Canceled);
        Assert.Equal([20], nullifyAllyLebu.CardIds);

        var ignoreEnemyLebu = await bot.DecideAsync(new ChooseCardsRequest
        {
            PlayerId = 1,
            Prompt = "是否使用【无懈可击】抵消【乐不思蜀】对 反贼张辽 的效果？",
            CandidateCardIds = [20],
            MinCount = 1,
            MaxCount = 1,
            AllowCancel = true,
        });
        Assert.True(ignoreEnemyLebu.Canceled);
    }

    [Fact]
    public async Task Discard_phase_keeps_Peach_and_Wuxie_and_discards_low_value_cards()
    {
        var bot = new BehaviorTreeBotAgent();
        var cards = new Dictionary<int, CardView>
        {
            [1] = new() { CardId = 1, DefinitionId = "tao", Name = "桃", Suit = (int)Suit.Heart, Rank = 3 },
            [2] = new() { CardId = 2, DefinitionId = "wuxie", Name = "无懈可击", Suit = (int)Suit.Club, Rank = 12 },
            [3] = new() { CardId = 3, DefinitionId = "shandian", Name = "闪电", Suit = (int)Suit.Spade, Rank = 1 },
            [4] = new() { CardId = 4, DefinitionId = "sha", Name = "杀", Suit = (int)Suit.Spade, Rank = 7 },
        };
        var view = new GameView
        {
            ViewerPlayerId = 0,
            TurnNumber = 1,
            CurrentPlayerId = 0,
            Hand = cards.Values.ToList(),
            Players = [new PlayerView { Id = 0, Name = "孙权", GeneralId = "sunquan", Hp = 2, MaxHp = 4, Alive = true, IsLord = true, Identity = "Lord" }],
            KnownCards = cards,
        };
        bot.BindViewProvider(_ => view);

        var decision = await bot.DecideAsync(new ChooseCardsRequest
        {
            PlayerId = 0,
            Prompt = "弃牌阶段：请弃置 2 张手牌",
            CandidateCardIds = [1, 2, 3, 4],
            MinCount = 2,
            MaxCount = 2,
            AllowCancel = false,
        });

        Assert.False(decision.Canceled);
        Assert.Equal(2, decision.CardIds.Count);
        Assert.Contains(3, decision.CardIds); // 弃闪电
        Assert.Contains(4, decision.CardIds); // 弃普通杀
        Assert.DoesNotContain(1, decision.CardIds); // 保留桃
        Assert.DoesNotContain(2, decision.CardIds); // 保留无懈
    }

    [Fact]
    public async Task TargetCard_selection_strips_enemy_equipment_and_helps_ally_clear_Lebu()
    {
        var bot = new BehaviorTreeBotAgent();
        var known = new Dictionary<int, CardView>
        {
            [100] = new() { CardId = 100, DefinitionId = "lebu", Name = "乐不思蜀", Suit = (int)Suit.Heart, Rank = 6 },
            [101] = new() { CardId = 101, DefinitionId = "zhuge", Name = "诸葛连弩", Suit = (int)Suit.Club, Rank = 1 },
        };
        var view = new GameView
        {
            ViewerPlayerId = 1,
            TurnNumber = 2,
            CurrentPlayerId = 1,
            Players =
            [
                new PlayerView { Id = 0, Name = "主公刘备", GeneralId = "liubei", Hp = 4, MaxHp = 5, Alive = true, IsLord = true, Identity = "Lord" },
                new PlayerView { Id = 1, Name = "忠臣甘宁", GeneralId = "ganning", Hp = 4, MaxHp = 4, Alive = true, Identity = "Loyalist" },
                new PlayerView { Id = 2, Name = "反贼张飞", GeneralId = "zhangfei", Hp = 4, MaxHp = 4, Alive = true, Identity = "Rebel" },
            ],
            KnownCards = known,
        };
        bot.BindViewProvider(_ => view);

        // 对敌人：绝不拆他判定区的乐不思蜀，优先拆诸葛连弩
        var enemyPick = await bot.DecideAsync(new ChooseTargetCardRequest
        {
            PlayerId = 1,
            TargetPlayerId = 2,
            Prompt = "过河拆桥：选择目标的一张牌",
            Options =
            [
                new TargetCardOption { Id = "judge:0", Zone = TargetCardZone.Judgment, Index = 0, CardId = 100, Label = "判定区：乐不思蜀" },
                new TargetCardOption { Id = "equip:Weapon", Zone = TargetCardZone.Equipment, EquipSlot = EquipSlot.Weapon, CardId = 101, Label = "装备区：诸葛连弩" },
                new TargetCardOption { Id = "hand:0", Zone = TargetCardZone.Hand, Index = 0, Label = "手牌 1" },
            ],
        });
        Assert.Equal("equip:Weapon", enemyPick.OptionId);

        // 对友方：优先拆判定区的乐不思蜀解控
        var allyPick = await bot.DecideAsync(new ChooseTargetCardRequest
        {
            PlayerId = 1,
            TargetPlayerId = 0,
            Prompt = "过河拆桥：选择目标的一张牌",
            Options =
            [
                new TargetCardOption { Id = "equip:Weapon", Zone = TargetCardZone.Equipment, EquipSlot = EquipSlot.Weapon, CardId = 101, Label = "装备区：诸葛连弩" },
                new TargetCardOption { Id = "judge:0", Zone = TargetCardZone.Judgment, Index = 0, CardId = 100, Label = "判定区：乐不思蜀" },
            ],
        });
        Assert.Equal("judge:0", allyPick.OptionId);
    }

    [Theory]
    [InlineData(5, 202601, false)]
    [InlineData(5, 202602, false)]
    [InlineData(8, 202603, false)]
    [InlineData(8, 202604, true)]
    public async Task Full_bot_military_struggle_matches_run_without_invalid_decisions_or_infinite_loops(
        int playerCount,
        int seed,
        bool useExpansionGenerals)
    {
        var generalPool = useExpansionGenerals
            ? new[] { "caopi", "dianwei", "xunyu", "zhangjiao", "lusu", "taishici", "dengai", "shenlvbu" }
            : new[] { "sunquan", "caocao", "liubei", "diaochan", "huanggai", "huatuo", "guanyu", "zhugeliang" };
        var players = Enumerable.Range(0, playerCount)
            .Select(seat => new PlayerSetup($"电脑{seat + 1}", generalPool[seat]))
            .ToArray();

        var bots = new Dictionary<int, IPlayerAgent>();
        for (var seat = 0; seat < playerCount; seat++)
        {
            bots[seat] = new BehaviorTreeBotAgent();
        }

        var setup = new GameSetup
        {
            Players = players,
            Deck = ClassicDeck.CreateMilitaryStruggleDeck(),
            Seed = seed,
            LuckCardCount = 3,
        };

        var engine = new GameEngine(setup, bots);
        BehaviorTreeBotAgent.BindAll(bots.Values, engine);

        await engine.RunOpeningLuckCardsAsync();

        var turnsPlayed = 0;
        const int maxTurns = 120;
        while (engine.State.Winner == GameWinner.None && turnsPlayed < maxTurns)
        {
            await engine.PlayTurnAsync();
            turnsPlayed++;
        }

        Assert.True(turnsPlayed > 0);
        Assert.Empty(engine.State.ProcessingArea);
    }

    [Fact]
    public void Modes_load_distinct_behavior_profiles_and_BindEngine_syncs_mode()
    {
        var junzhengProfile = BotBehaviorProfileRegistry.Get(GameMode.Junzheng);
        var guozhanProfile = BotBehaviorProfileRegistry.Get(GameMode.Guozhan);

        Assert.IsType<JunzhengBehaviorProfile>(junzhengProfile);
        Assert.IsType<GuozhanBehaviorProfile>(guozhanProfile);
        Assert.NotSame(junzhengProfile.Evaluator, guozhanProfile.Evaluator);

        var agents = new Dictionary<int, IPlayerAgent>();
        for (var seat = 0; seat < 5; seat++)
        {
            agents[seat] = new BehaviorTreeBotAgent();
        }

        var setup = new GameSetup
        {
            Mode = GameMode.Guozhan,
            Players =
            [
                new PlayerSetup("P0", "caocao"),
                new PlayerSetup("P1", "simayi"),
                new PlayerSetup("P2", "liubei"),
                new PlayerSetup("P3", "guanyu"),
                new PlayerSetup("P4", "sunquan"),
            ],
            Deck = ClassicDeck.CreateMilitaryStruggleDeck(),
            Seed = 20261224,
        };

        var engine = new GameEngine(setup, agents);
        BehaviorTreeBotAgent.BindAll(agents.Values, engine);

        foreach (var bot in agents.Values.Cast<BehaviorTreeBotAgent>())
        {
            Assert.Equal(GameMode.Guozhan, bot.Mode);
            Assert.IsType<GuozhanBehaviorProfile>(bot.Profile);
            Assert.IsType<GuozhanTacticalEvaluator>(bot.Blackboard.Evaluator);
        }
    }

    [Fact]
    public void Guozhan_evaluator_allies_by_kingdom_and_prioritizes_largest_enemy_faction()
    {
        var bot = new BehaviorTreeBotAgent(mode: GameMode.Guozhan);
        var view = new GameView
        {
            ViewerPlayerId = 0,
            Mode = GameMode.Guozhan,
            TurnNumber = 2,
            CurrentPlayerId = 0,
            Players =
            [
                // 自己：蜀势力，且故意标为 Rebel（验证国战不按身份局判定）
                new PlayerView { Id = 0, Name = "刘备", GeneralId = "liubei", Kingdom = (int)Kingdom.Shu, Hp = 4, MaxHp = 4, Alive = true, Identity = "Rebel" },
                // 同势力队友：蜀势力，故意标为 Lord（验证国战仍视为友方）
                new PlayerView { Id = 1, Name = "关羽", GeneralId = "guanyu", Kingdom = (int)Kingdom.Shu, Hp = 2, MaxHp = 4, Alive = true, IsLord = true, Identity = "Lord" },
                // 敌对大国：魏国 3 人
                new PlayerView { Id = 2, Name = "曹操", GeneralId = "caocao", Kingdom = (int)Kingdom.Wei, Hp = 3, MaxHp = 4, Alive = true },
                new PlayerView { Id = 3, Name = "司马懿", GeneralId = "simayi", Kingdom = (int)Kingdom.Wei, Hp = 3, MaxHp = 3, Alive = true },
                new PlayerView { Id = 4, Name = "张辽", GeneralId = "zhangliao", Kingdom = (int)Kingdom.Wei, Hp = 3, MaxHp = 4, Alive = true },
                // 敌对小国：吴国 1 人（同为 3 血、0 手牌，便于对比大国均衡加权）
                new PlayerView { Id = 5, Name = "孙权", GeneralId = "sunquan", Kingdom = (int)Kingdom.Wu, Hp = 3, MaxHp = 4, Alive = true },
            ],
        };
        bot.Blackboard.Refresh(0, view);

        Assert.True(bot.Blackboard.IsAlly(1));
        Assert.True(bot.Blackboard.IsEnemy(2));
        Assert.True(bot.Blackboard.IsEnemy(5));
        // 大国均衡：3 人魏国曹操的集火优先级应明显高于 1 人吴国孙权
        Assert.True(
            bot.Blackboard.EvaluateEnemyPriority(2) > bot.Blackboard.EvaluateEnemyPriority(5),
            "Guozhan AI should prioritize targeting the largest enemy faction.");
    }

    [Fact]
    public async Task Guozhan_and_Junzheng_play_phase_trees_make_distinct_decisions()
    {
        var bagua = new CardView { CardId = 10, DefinitionId = "bagua", Name = "八卦阵", Suit = (int)Suit.Spade, Rank = 2, Slot = nameof(EquipSlot.Armor) };
        var sha = new CardView { CardId = 11, DefinitionId = "sha", Name = "杀", Suit = (int)Suit.Spade, Rank = 7 };
        var nanman = new CardView { CardId = 12, DefinitionId = "nanman", Name = "南蛮入侵", Suit = (int)Suit.Spade, Rank = 13 };

        var sharedView = new GameView
        {
            ViewerPlayerId = 0,
            TurnNumber = 2,
            CurrentPlayerId = 0,
            Hand = [bagua, sha, nanman],
            KnownCards = new Dictionary<int, CardView>
            {
                [10] = bagua,
                [11] = sha,
                [12] = nanman,
            },
            Players =
            [
                new PlayerView { Id = 0, Name = "刘备", GeneralId = "liubei", Kingdom = (int)Kingdom.Shu, Hp = 4, MaxHp = 4, Alive = true, IsLord = true, Identity = "Lord" },
                new PlayerView { Id = 1, Name = "关羽", GeneralId = "guanyu", Kingdom = (int)Kingdom.Shu, Hp = 1, MaxHp = 4, Alive = true, Identity = "Loyalist" },
                new PlayerView { Id = 2, Name = "曹操", GeneralId = "caocao", Kingdom = (int)Kingdom.Wei, Hp = 3, MaxHp = 4, Alive = true, Identity = "Rebel" },
                new PlayerView { Id = 3, Name = "司马懿", GeneralId = "simayi", Kingdom = (int)Kingdom.Wei, Hp = 3, MaxHp = 3, Alive = true, Identity = "Rebel" },
                new PlayerView { Id = 4, Name = "孙权", GeneralId = "sunquan", Kingdom = (int)Kingdom.Wu, Hp = 3, MaxHp = 4, Alive = true, Identity = "Rebel" },
            ],
        };

        var playRequest = new PlayPhaseRequest
        {
            PlayerId = 0,
            Prompt = "出牌阶段",
            Options =
            [
                new PlayOption { Id = "card:10", Kind = PlayOptionKind.UseCard, CardId = 10, Label = "装备八卦阵" },
                new PlayOption { Id = "card:11->2", Kind = PlayOptionKind.UseCard, CardId = 11, TargetIds = [2], Label = "对曹操使用杀" },
                new PlayOption { Id = "end", Kind = PlayOptionKind.EndPhase, Label = "结束出牌" },
            ],
        };

        // 同一局面下：军争优先直接出杀压血，国战优先穿八卦阵稳固防线
        var junzhengBot = new BehaviorTreeBotAgent(mode: GameMode.Junzheng, viewProvider: _ => sharedView);
        var guozhanBot = new BehaviorTreeBotAgent(mode: GameMode.Guozhan, viewProvider: _ => sharedView);

        var junzhengDecision = await junzhengBot.DecideAsync(playRequest);
        var guozhanDecision = await guozhanBot.DecideAsync(playRequest);

        Assert.Equal("card:11->2", junzhengDecision.OptionId);
        Assert.Equal("card:10", guozhanDecision.OptionId);

        // 国战谨慎 AOE：存在 1 血同势力队友时，拒绝放南蛮入侵
        var aoeRequest = new PlayPhaseRequest
        {
            PlayerId = 0,
            Prompt = "出牌阶段",
            Options =
            [
                new PlayOption { Id = "card:12", Kind = PlayOptionKind.UseCard, CardId = 12, Label = "南蛮入侵" },
                new PlayOption { Id = "end", Kind = PlayOptionKind.EndPhase, Label = "结束出牌" },
            ],
        };
        var guozhanAoeDecision = await guozhanBot.DecideAsync(aoeRequest);
        Assert.Equal("end", guozhanAoeDecision.OptionId);
    }

    [Fact]
    public async Task Guozhan_choose_option_tree_decides_reveal_based_on_allies_and_hp()
    {
        var bot = new BehaviorTreeBotAgent(mode: GameMode.Guozhan);
        var revealRequest = new ChooseOptionRequest
        {
            PlayerId = 0,
            Prompt = "国战：是否亮将明置主将？",
            AllowCancel = false,
            Options =
            [
                new DecisionOption("reveal", "明置主将"),
                new DecisionOption("keep_hidden", "保持暗置"),
            ],
        };

        // 孤立且低血（Hp=2 且无同势力队友）-> 保持暗置苟活
        bot.BindViewProvider(_ => new GameView
        {
            ViewerPlayerId = 0,
            Mode = GameMode.Guozhan,
            Players =
            [
                new PlayerView { Id = 0, Name = "孙权", GeneralId = "sunquan", Kingdom = (int)Kingdom.Wu, Hp = 2, MaxHp = 4, Alive = true },
                new PlayerView { Id = 1, Name = "曹操", GeneralId = "caocao", Kingdom = (int)Kingdom.Wei, Hp = 4, MaxHp = 4, Alive = true },
                new PlayerView { Id = 2, Name = "刘备", GeneralId = "liubei", Kingdom = (int)Kingdom.Shu, Hp = 4, MaxHp = 4, Alive = true },
            ],
        });
        var lowHpIsolated = await bot.DecideAsync(revealRequest);
        Assert.Equal("keep_hidden", lowHpIsolated.OptionId);

        // 场上有同势力队友 -> 积极亮将建立阵营联动
        bot.BindViewProvider(_ => new GameView
        {
            ViewerPlayerId = 0,
            Mode = GameMode.Guozhan,
            Players =
            [
                new PlayerView { Id = 0, Name = "孙权", GeneralId = "sunquan", Kingdom = (int)Kingdom.Wu, Hp = 2, MaxHp = 4, Alive = true },
                new PlayerView { Id = 1, Name = "周瑜", GeneralId = "zhouyu", Kingdom = (int)Kingdom.Wu, Hp = 3, MaxHp = 3, Alive = true },
                new PlayerView { Id = 2, Name = "曹操", GeneralId = "caocao", Kingdom = (int)Kingdom.Wei, Hp = 4, MaxHp = 4, Alive = true },
            ],
        });
        var withAlly = await bot.DecideAsync(revealRequest);
        Assert.Equal("reveal", withAlly.OptionId);
    }

    [Fact]
    public async Task Custom_behavior_profile_can_be_injected_without_modifying_agent()
    {
        var customProfile = new AlwaysEndPhaseTestProfile();
        var bot = new BehaviorTreeBotAgent(customProfile);

        var decision = await bot.DecideAsync(new PlayPhaseRequest
        {
            PlayerId = 0,
            Prompt = "出牌阶段",
            Options =
            [
                new PlayOption { Id = "card:1", Kind = PlayOptionKind.UseCard, CardId = 1, Label = "使用桃" },
                new PlayOption { Id = "end", Kind = PlayOptionKind.EndPhase, Label = "结束出牌" },
            ],
        });

        Assert.Same(customProfile, bot.Profile);
        Assert.Equal("end", decision.OptionId);
    }

    private sealed class AlwaysEndPhaseTestProfile : IBotBehaviorProfile
    {
        public GameMode Mode => GameMode.Junzheng;
        public string Name => "自定义测试行为树";
        public IBotTacticalEvaluator Evaluator => JunzhengTacticalEvaluator.Instance;

        public IBtNode<PlayPhaseContext> BuildPlayPhaseTree() =>
            new BtAction<PlayPhaseContext>(ctx =>
            {
                var end = ctx.Request.Options.First(o => o.Kind == PlayOptionKind.EndPhase);
                return ctx.ChooseOption(end);
            });

        public IBtNode<ChooseCardsContext> BuildChooseCardsTree() =>
            ReactionTreeBuilder.BuildStandardChooseCardsTree();

        public IBtNode<ChooseOptionContext> BuildChooseOptionTree() =>
            ReactionTreeBuilder.BuildStandardChooseOptionTree();

        public IBtNode<ChooseTargetCardContext> BuildChooseTargetCardTree() =>
            ReactionTreeBuilder.BuildStandardChooseTargetCardTree();
    }
}
