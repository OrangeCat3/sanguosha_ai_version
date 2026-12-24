using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Skills;

namespace Sanguosha.Core.Tests;

public class AtomicActionTests
{
    private static GameEngine CreateTwoPlayerEngine(string general0 = "guanyu", string general1 = "zhangfei")
    {
        var deck = ClassicDeck.CreateOlMilitaryStruggleDeck();
        var setup = new GameSetup
        {
            Seed = 2026,
            Deck = deck,
            ShuffleDeck = false,
            InitialHandSize = 0,
            FixedIdentities = [Identity.Lord, Identity.Rebel],
            Players =
            [
                new PlayerSetup("P0", general0),
                new PlayerSetup("P1", general1),
            ],
        };
        var agents = new Dictionary<int, IPlayerAgent>
        {
            [0] = new PassiveTestAgent(),
            [1] = new PassiveTestAgent(),
        };
        return new GameEngine(setup, agents);
    }

    [Fact]
    public async Task DrawCardsAction_supports_BeforeDrawCards_modification_and_After_events()
    {
        var engine = CreateTwoPlayerEngine();
        var drawnEventCount = 0;
        var movedEventCount = 0;
        IReadOnlyList<int>? observedIds = null;

        engine.State.Player(0).Skills.Add("测试多摸");
        engine.RegisterSkill(new DelegateSkill(
            "测试多摸",
            [GameEventType.BeforeDrawCards, GameEventType.AfterCardsDrawn, GameEventType.AfterCardsMoved],
            (_, owner, ev, _) =>
            {
                if (ev.Target?.Id != owner.Id)
                {
                    return Task.CompletedTask;
                }

                if (ev.Type == GameEventType.BeforeDrawCards)
                {
                    ev.Amount += 1;
                }
                else if (ev.Type == GameEventType.AfterCardsDrawn)
                {
                    drawnEventCount++;
                    observedIds = ev.CardIds;
                }
                else if (ev.Type == GameEventType.AfterCardsMoved)
                {
                    movedEventCount++;
                }

                return Task.CompletedTask;
            }));

        var drawn = await engine.ExecuteAsync(new DrawCardsAction(0, 2));

        Assert.Equal(3, drawn.Count);
        Assert.Equal(3, engine.State.Player(0).Hand.Count);
        Assert.Equal(1, drawnEventCount);
        Assert.Equal(1, movedEventCount);
        Assert.Equal(drawn, observedIds);
    }

    [Fact]
    public async Task MoveCardsAction_discards_batch_atomically_and_fires_AfterCardsMoved_once()
    {
        var engine = CreateTwoPlayerEngine(general0: "luxun");
        var p0 = engine.State.Player(0);
        await engine.DrawCardsAsync(0, 3);
        var toDiscard = p0.Hand.ToArray();

        var afterMoves = new List<IReadOnlyList<int>>();
        p0.Skills.Add("测试监听移牌");
        engine.RegisterSkill(new DelegateSkill(
            "测试监听移牌",
            [GameEventType.AfterCardsMoved],
            (_, _, ev, _) =>
            {
                if (ev.FromZone == CardZone.Hand && ev.ToZone == CardZone.DiscardPile && ev.CardIds is not null)
                {
                    afterMoves.Add(ev.CardIds.ToArray());
                }

                return Task.CompletedTask;
            }));

        var moved = await engine.ExecuteAsync(MoveCardsAction.DiscardFromHand(0, toDiscard));

        Assert.Equal(3, moved.Count);
        Assert.Single(afterMoves);
        Assert.Equal(toDiscard, afterMoves[0]);
        // 陆逊【连营】应在批量失去全部 3 张手牌后只触发 1 次（摸 1 张）。
        Assert.Single(p0.Hand);
        Assert.Equal(3, engine.State.DiscardPile.Count);
    }

    [Fact]
    public async Task MoveCardsAction_can_be_canceled_in_BeforeCardsMove()
    {
        var engine = CreateTwoPlayerEngine();
        await engine.DrawCardsAsync(0, 2);
        var p0 = engine.State.Player(0);
        var originalHand = p0.Hand.ToArray();

        p0.Skills.Add("测试禁弃");
        engine.RegisterSkill(new DelegateSkill(
            "测试禁弃",
            [GameEventType.BeforeCardsMove],
            (_, owner, ev, _) =>
            {
                if (ev.Source?.Id == owner.Id && ev.MoveReason == CardMoveReason.Discard)
                {
                    ev.Cancel = true;
                }

                return Task.CompletedTask;
            }));

        var action = MoveCardsAction.DiscardFromHand(0, originalHand);
        var moved = await engine.ExecuteAsync(action);

        Assert.True(action.Canceled);
        Assert.Empty(moved);
        Assert.Equal(originalHand, p0.Hand.ToArray());
        Assert.Empty(engine.State.DiscardPile);
    }

    [Fact]
    public async Task DealDamageAction_BeforeDamage_can_replace_damage_with_LoseHpAction()
    {
        var engine = CreateTwoPlayerEngine();
        var p0 = engine.State.Player(0);
        var p1 = engine.State.Player(1);
        var damagedFired = false;
        var loseHpFired = false;

        p0.Skills.Add("测试绝情包装");
        engine.RegisterSkill(new DelegateSkill(
            "测试绝情包装",
            [GameEventType.BeforeDamage, GameEventType.Damaged, GameEventType.AfterLoseHp],
            async (eng, owner, ev, ct) =>
            {
                if (ev.Type == GameEventType.BeforeDamage && ev.Source?.Id == owner.Id && ev.Target is not null)
                {
                    ev.Cancel = true;
                    await eng.ExecuteAsync(new LoseHpAction(ev.Target.Id, ev.Amount, owner.Id), ct);
                }
                else if (ev.Type == GameEventType.Damaged)
                {
                    damagedFired = true;
                }
                else if (ev.Type == GameEventType.AfterLoseHp)
                {
                    loseHpFired = true;
                }
            }));

        var action = new DealDamageAction(0, 1, 2);
        await engine.ExecuteAsync(action);

        Assert.True(action.Canceled);
        Assert.False(damagedFired);
        Assert.True(loseHpFired);
        Assert.Equal(p1.MaxHp - 2, p1.Hp);
        Assert.Equal(0, engine.ActionDepth);
    }

    [Fact]
    public async Task DamageMod_and_RecoverHpAction_events_modify_and_report_amounts()
    {
        var engine = CreateTwoPlayerEngine();
        var p0 = engine.State.Player(0);
        var p1 = engine.State.Player(1);
        var observedRecovered = 0;

        p0.Skills.Add("测试增伤回血");
        engine.RegisterSkill(new DelegateSkill(
            "测试增伤回血",
            [GameEventType.DamageMod, GameEventType.BeforeRecoverHp, GameEventType.AfterRecoverHp],
            (_, owner, ev, _) =>
            {
                if (ev.Type == GameEventType.DamageMod && ev.Source?.Id == owner.Id)
                {
                    ev.Amount += 1;
                }
                else if (ev.Type == GameEventType.BeforeRecoverHp && ev.Target?.Id == p1.Id)
                {
                    ev.Amount += 1;
                }
                else if (ev.Type == GameEventType.AfterRecoverHp && ev.Target?.Id == p1.Id)
                {
                    observedRecovered = ev.Amount;
                }

                return Task.CompletedTask;
            }));

        await engine.DealDamageAsync(0, 1, 1);
        Assert.Equal(p1.MaxHp - 2, p1.Hp);

        var recovered = await engine.RecoverHpAsync(1, 1, sourceId: 0);
        Assert.Equal(2, recovered);
        Assert.Equal(2, observedRecovered);
        Assert.Equal(p1.MaxHp, p1.Hp);
    }

    [Fact]
    public async Task State_actions_TurnOver_Chain_ChangeMark_Judge_and_BeforeDeath_work_through_pipeline()
    {
        var engine = CreateTwoPlayerEngine();
        var p0 = engine.State.Player(0);
        var p1 = engine.State.Player(1);
        var events = new List<GameEventType>();

        p0.Skills.Add("测试状态监听");
        engine.RegisterSkill(new DelegateSkill(
            "测试状态监听",
            [
                GameEventType.AfterTurnOver,
                GameEventType.AfterChainChanged,
                GameEventType.AfterMarkChanged,
                GameEventType.JudgeFinished,
                GameEventType.BeforeDeath,
            ],
            (_, _, ev, _) =>
            {
                events.Add(ev.Type);
                if (ev.Type == GameEventType.BeforeDeath && ev.Target?.Id == 1)
                {
                    ev.Cancel = true;
                }

                return Task.CompletedTask;
            }));

        Assert.True(await engine.ExecuteAsync(new TurnOverAction(1, sourceId: 0)));
        Assert.Contains("翻面", p1.Flags);
        Assert.False(await engine.ExecuteAsync(new TurnOverAction(1, sourceId: 0)));
        Assert.DoesNotContain("翻面", p1.Flags);

        Assert.True(await engine.ExecuteAsync(new ChainAction(1, targetState: true, sourceId: 0)));
        Assert.True(p1.IsChained);
        // 设置相同状态不重复触发事件
        Assert.True(await engine.ExecuteAsync(new ChainAction(1, targetState: true, sourceId: 0)));

        Assert.Equal(3, await engine.ExecuteAsync(new ChangeMarkAction(0, MarkKind.Ren, 3, reason: "测试")));
        Assert.Equal(0, await engine.ExecuteAsync(new ChangeMarkAction(0, MarkKind.Ren, -10, reason: "测试")));
        Assert.Equal(1, await engine.ExecuteAsync(new ChangeMarkAction(0, MarkKind.Kuangfeng, 1, targetPlayerId: 1)));
        Assert.Contains(1, p0.KuangfengTargets);

        var judgment = await engine.ExecuteAsync(new JudgeAction(0));
        Assert.Contains(judgment.CardId, engine.State.ProcessingArea);

        var killAction = new KillPlayerAction(1, killerId: 0);
        await engine.ExecuteAsync(killAction);
        Assert.True(killAction.Canceled);
        Assert.True(p1.Alive);

        Assert.Equal(2, events.Count(e => e == GameEventType.AfterTurnOver));
        Assert.Single(events, e => e == GameEventType.AfterChainChanged);
        Assert.Equal(3, events.Count(e => e == GameEventType.AfterMarkChanged));
        Assert.Single(events, e => e == GameEventType.JudgeFinished);
        Assert.Single(events, e => e == GameEventType.BeforeDeath);
    }

    [Fact]
    public async Task Nested_actions_enforce_MaxActionDepth_and_restore_depth_on_error()
    {
        var engine = CreateTwoPlayerEngine();
        var p0 = engine.State.Player(0);
        p0.Skills.Add("测试无限递归");
        engine.RegisterSkill(new DelegateSkill(
            "测试无限递归",
            [GameEventType.AfterMarkChanged],
            async (eng, owner, _, ct) =>
            {
                await eng.ExecuteAsync(new ChangeMarkAction(owner.Id, MarkKind.Rage, 1), ct);
            }));

        await Assert.ThrowsAsync<GameRuleException>(() =>
            engine.ExecuteAsync(new ChangeMarkAction(0, MarkKind.Rage, 1)));

        Assert.Equal(0, engine.ActionDepth);
    }

    [Fact]
    public async Task TakeFromDrawPileAction_supports_top_bottom_zone_placement_and_Before_After_hooks()
    {
        var engine = CreateTwoPlayerEngine();
        var p0 = engine.State.Player(0);
        var originalTop = engine.State.DrawPile[0];
        var originalSecond = engine.State.DrawPile[1];
        var originalBottom = engine.State.DrawPile[^1];

        var observedReasons = new List<CardMoveReason>();
        p0.Skills.Add("测试取牌监听");
        engine.RegisterSkill(new DelegateSkill(
            "测试取牌监听",
            [GameEventType.BeforeTakeFromDrawPile, GameEventType.AfterTakenFromDrawPile],
            (_, _, ev, _) =>
            {
                if (ev.Type == GameEventType.BeforeTakeFromDrawPile && ev.MoveReason == CardMoveReason.SpecialZone)
                {
                    ev.Amount += 1;
                }
                else if (ev.Type == GameEventType.AfterTakenFromDrawPile)
                {
                    observedReasons.Add(ev.MoveReason);
                }

                return Task.CompletedTask;
            }));

        // 1. 顶部亮牌（不置入区域，供调用方自行展示/分配）
        var revealed = await engine.ExecuteAsync(TakeFromDrawPileAction.RevealTop(1, sourceId: 0));
        Assert.Equal([originalTop], revealed);
        Assert.DoesNotContain(originalTop, engine.State.DrawPile);
        Assert.DoesNotContain(originalTop, p0.Hand);

        // 2. 从牌堆底取牌置入处理区
        var fromBottom = await engine.ExecuteAsync(new TakeFromDrawPileAction(
            count: 1,
            destinationZone: CardZone.ProcessingArea,
            sourceId: 0,
            reason: CardMoveReason.Reveal,
            fromBottom: true));
        Assert.Equal([originalBottom], fromBottom);
        Assert.Contains(originalBottom, engine.State.ProcessingArea);

        // 3. 置入专属区并由 BeforeTakeFromDrawPile 动态加 1 张
        var toStars = await engine.ExecuteAsync(TakeFromDrawPileAction.ToZone(
            count: 1,
            destinationZone: CardZone.StarCards,
            destinationPlayerId: 0,
            sourceId: 0,
            reason: CardMoveReason.SpecialZone));
        Assert.Equal(2, toStars.Count);
        Assert.Equal(originalSecond, toStars[0]);
        Assert.Equal(toStars, p0.StarCards);
        Assert.Equal(3, observedReasons.Count);
    }

    [Fact]
    public async Task TakeFromDrawPileAction_refills_empty_draw_pile_fires_DrawPileRefilled_and_respects_ThrowIfExhausted()
    {
        var engine = CreateTwoPlayerEngine();
        var p0 = engine.State.Player(0);
        var refillCounts = new List<int>();
        p0.Skills.Add("测试洗牌监听");
        engine.RegisterSkill(new DelegateSkill(
            "测试洗牌监听",
            [GameEventType.DrawPileRefilled],
            (_, _, ev, _) =>
            {
                refillCounts.Add(ev.Amount);
                return Task.CompletedTask;
            }));

        // 构造牌堆剩 1 张、弃牌堆有 2 张的场景
        var cardA = engine.State.DrawPile[0];
        var cardB = engine.State.DrawPile[1];
        var cardC = engine.State.DrawPile[2];
        engine.State.DrawPile.Clear();
        engine.State.DiscardPile.Clear();
        engine.State.DrawPile.Add(cardA);
        engine.State.DiscardPile.Add(cardB);
        engine.State.DiscardPile.Add(cardC);

        // 请求取 5 张且 ThrowIfExhausted=false：先取 cardA，洗牌补入 2 张后再取 2 张，共返回 3 张
        var taken = await engine.ExecuteAsync(TakeFromDrawPileAction.RevealTop(5, sourceId: 0, throwIfExhausted: false));
        Assert.Equal(3, taken.Count);
        Assert.Equal(cardA, taken[0]);
        Assert.Single(refillCounts);
        Assert.Equal(2, refillCounts[0]);
        Assert.Empty(engine.State.DrawPile);
        Assert.Empty(engine.State.DiscardPile);

        // 牌堆与弃牌堆均为空时，ThrowIfExhausted=true 应抛出规则异常
        await Assert.ThrowsAsync<GameRuleException>(() =>
            engine.ExecuteAsync(TakeFromDrawPileAction.ToProcessingArea(1, sourceId: 0, throwIfExhausted: true)));
    }

    [Fact]
    public async Task DrawCards_and_Judge_route_through_TakeFromDrawPileAction()
    {
        var engine = CreateTwoPlayerEngine();
        var p0 = engine.State.Player(0);
        var takenEvents = new List<(CardMoveReason Reason, CardZone? ToZone, int Count)>();

        p0.Skills.Add("测试统一取牌监控");
        engine.RegisterSkill(new DelegateSkill(
            "测试统一取牌监控",
            [GameEventType.AfterTakenFromDrawPile],
            (_, _, ev, _) =>
            {
                takenEvents.Add((ev.MoveReason, ev.ToZone, ev.Amount));
                return Task.CompletedTask;
            }));

        await engine.ExecuteAsync(new DrawCardsAction(0, 2));
        await engine.ExecuteAsync(new JudgeAction(0));

        Assert.Equal(2, takenEvents.Count);
        Assert.Equal((CardMoveReason.Draw, CardZone.Hand, 2), takenEvents[0]);
        Assert.Equal((CardMoveReason.Judge, CardZone.ProcessingArea, 1), takenEvents[1]);
    }

    private sealed class DelegateSkill : Skill
    {
        private readonly Func<GameEngine, PlayerState, GameEvent, CancellationToken, Task> _handler;

        public DelegateSkill(
            string name,
            IReadOnlyCollection<GameEventType> triggerEvents,
            Func<GameEngine, PlayerState, GameEvent, CancellationToken, Task> handler)
        {
            Name = name;
            TriggerEvents = triggerEvents;
            _handler = handler;
        }

        public override string Name { get; }

        public override IReadOnlyCollection<GameEventType> TriggerEvents { get; }

        public override Task TriggerAsync(
            GameEngine engine,
            PlayerState owner,
            GameEvent gameEvent,
            CancellationToken cancellationToken) =>
            _handler(engine, owner, gameEvent, cancellationToken);
    }

    private sealed class PassiveTestAgent : IPlayerAgent
    {
        public ValueTask<PlayerDecision> DecideAsync(DecisionRequest request, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(request switch
            {
                PlayPhaseRequest => PlayerDecision.Cancel(),
                ChooseOptionRequest opt => opt.AllowCancel
                    ? PlayerDecision.Cancel()
                    : PlayerDecision.Option(opt.Options[0].Id),
                ChooseCardsRequest cards => cards.AllowCancel
                    ? PlayerDecision.Cancel()
                    : PlayerDecision.Cards(cards.CandidateCardIds.Take(cards.MinCount).ToArray()),
                _ => PlayerDecision.Cancel(),
            });
    }
}
