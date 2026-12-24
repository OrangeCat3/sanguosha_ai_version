using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;

namespace Sanguosha.Core.Game;

public enum GameEventType
{
    /// <summary>Before cards are taken from the draw pile (for drawing, judging, revealing, etc.).</summary>
    BeforeTakeFromDrawPile,

    /// <summary>After cards have been taken from the draw pile.</summary>
    AfterTakenFromDrawPile,

    /// <summary>After an empty draw pile has been refilled by shuffling the discard pile.</summary>
    DrawPileRefilled,

    /// <summary>Before cards are drawn from the draw pile into a player's hand.</summary>
    BeforeDrawCards,

    /// <summary>After cards have been drawn into a player's hand.</summary>
    AfterCardsDrawn,

    /// <summary>Before a batch of cards moves between two zones.</summary>
    BeforeCardsMove,

    /// <summary>After a batch of cards has moved between two zones.</summary>
    AfterCardsMoved,

    /// <summary>Before damage is applied (skills may cancel or replace with HP loss).</summary>
    BeforeDamage,

    /// <summary>Damage amount / armor-ignore modification phase before HP is deducted.</summary>
    DamageMod,

    /// <summary>After a living source has dealt damage (even if the target died from it).</summary>
    DamageDealt,

    /// <summary>After a living target has taken damage and finished dying rescue checks.</summary>
    Damaged,

    /// <summary>Before direct HP loss is applied.</summary>
    BeforeLoseHp,

    /// <summary>After a living target has finished direct HP loss and dying rescue checks.</summary>
    AfterLoseHp,

    /// <summary>Before HP recovery is applied (skills may modify amount or cancel).</summary>
    BeforeRecoverHp,

    /// <summary>After HP (or 【不屈】创牌) has been recovered.</summary>
    AfterRecoverHp,

    /// <summary>A judgment card has been revealed, before its effect is evaluated.</summary>
    Judging,

    /// <summary>After a judgment card has been finalized and logged.</summary>
    JudgeFinished,

    /// <summary>After a player's general card has been flipped face-down or face-up.</summary>
    AfterTurnOver,

    /// <summary>After a player's iron-chain state has changed.</summary>
    AfterChainChanged,

    /// <summary>After a player's named general mark (忍/暴怒/梦魇/狂风/大雾) has changed.</summary>
    AfterMarkChanged,

    /// <summary>Before a character is marked dead (rarely canceled by prevention hooks).</summary>
    BeforeDeath,

    /// <summary>A character has died (before their cards are discarded).</summary>
    Death,

    /// <summary>After a dead character's zones have been discarded (e.g. 断肠/挥泪/武魂/连破).</summary>
    AfterDeath,

    /// <summary>Start of a player's turn (before prepare phase, e.g. pending 屯田 judgments).</summary>
    TurnStart,

    /// <summary>Start of the prepare phase (awakening skills so newly gained skills can trigger in PreparePhase).</summary>
    PreparePhaseStart,

    /// <summary>Prepare phase trigger window (e.g. 英魂/观星/洛神).</summary>
    PreparePhase,

    /// <summary>Draw phase trigger window (replacement skills cancel normal draw; modifiers adjust Amount).</summary>
    DrawPhase,

    /// <summary>After normal draw-phase cards have been drawn (e.g. 好施分牌/七星换牌).</summary>
    AfterDrawPhase,

    /// <summary>After cards have been discarded in the discard phase (e.g. 忍戒/固政/琴音/旋风).</summary>
    DiscardPhaseFinished,

    /// <summary>Finish phase trigger window (e.g. 据守/闭月/崩坏/狂风/大雾/举荐).</summary>
    FinishPhase,

    /// <summary>After a 【杀】 target is confirmed, before armor checks (e.g. 激昂/享乐/流离/毅重).</summary>
    SlashTargetConfirmed,

    /// <summary>After 【杀】 passes armor checks, before 【闪】 response (e.g. 铁骑/烈弓).</summary>
    SlashSpecified,

    /// <summary>After a player uses or plays 【闪】 (via hand or 八卦阵; e.g. 雷击).</summary>
    JinkUsed,

    /// <summary>After a 【杀】 is dodged by 【闪】 (e.g. 猛进).</summary>
    SlashDodged,

    /// <summary>After a 【杀】 deals damage and both source and target remain alive (e.g. 破军/悲歌/烈刃).</summary>
    SlashDamaged,

    /// <summary>After a 【决斗】 target is confirmed (e.g. 激昂).</summary>
    DuelTargetConfirmed,

    /// <summary>When a player uses a non-delayed trick card, including 【无懈可击】 (e.g. 无谋/集智/极略·集智).</summary>
    TrickUsed,

    /// <summary>After 【南蛮入侵】 finishes resolving across all targets (e.g. 祸首/巨象).</summary>
    NanmanResolved,

    /// <summary>After armor/狂风/大雾 damage modifiers, immediately before HP is deducted (e.g. 天香).</summary>
    DamageTaking,

    /// <summary>Immediately after HP is deducted by damage, before dying rescue checks (e.g. 武魂梦魇).</summary>
    DamageInflicted,

    /// <summary>When a player enters the dying state (e.g. 绝境).</summary>
    DyingStart,

    /// <summary>During the dying rescue loop before asking players for 【桃】/【酒】 (e.g. 涅槃/不屈/补益/酒诗).</summary>
    Dying,

    /// <summary>After a player survives and exits the dying state (e.g. 绝境).</summary>
    DyingFinished,

    /// <summary>When a player needs to play a 【闪】 to answer a 【杀】 or 【万箭齐发】 (e.g. 护驾).</summary>
    JinkRequested,

    /// <summary>When a player needs to play a 【杀】 to answer 【借刀杀人】, 【南蛮入侵】, or 【决斗】 (e.g. 激将).</summary>
    SlashRequested,

    /// <summary>When a rescuer uses 【桃】/【酒】 on a dying player, before HP recovery is applied (e.g. 救援).</summary>
    DyingPeachUsed,

    /// <summary>At the end of a player's judgment phase (e.g. 颂威).</summary>
    JudgmentPhaseFinished,

    /// <summary>At match initialization before deck shuffling (e.g. 化身, 狂暴).</summary>
    GameStart,

    /// <summary>Immediately after initial hands are dealt (e.g. 七星).</summary>
    InitialHandsDealt,

    /// <summary>Async opening event fired once right before the first turn starts (e.g. 七星开局换牌, 化身开局选技).</summary>
    MatchStart,

    /// <summary>At the start of a player's judgment phase; set <see cref="GameEvent.Cancel"/> to skip (e.g. 巧变).</summary>
    JudgmentPhaseStart,

    /// <summary>At the start of a player's play phase; set <see cref="GameEvent.Cancel"/> to skip (e.g. 巧变).</summary>
    PlayPhaseStart,

    /// <summary>At the start of a player's discard phase when hand exceeds limit; set <see cref="GameEvent.Cancel"/> to skip (e.g. 巧变).</summary>
    DiscardPhaseStart,

    /// <summary>At the end of a player's turn before passing to the next seat (e.g. 连破).</summary>
    TurnEnd,
}

/// <summary>Mutable payload passed to trigger skills during atomic action execution.</summary>
public sealed class GameEvent
{
    public required GameEventType Type { get; init; }
    public PlayerState? Source { get; init; }
    public PlayerState? Target { get; init; }
    public int? CardId { get; set; }
    public IReadOnlyList<int>? CardIds { get; set; }
    public CardDefinition? CardDefinition { get; init; }
    public int Amount { get; set; }
    public DamageNature Nature { get; init; }
    public CardZone? FromZone { get; init; }
    public CardZone? ToZone { get; init; }
    public CardMoveReason MoveReason { get; init; }
    public MarkKind? Mark { get; init; }
    public bool? NewBoolState { get; init; }
    public bool IgnoreArmor { get; set; }
    public bool JinkProhibited { get; set; }
    public int? DistanceAtDamage { get; init; }
    public PlayerState? ExtraTurnPlayer { get; set; }
    public bool IsSynchronous { get; set; }
    public bool Cancel { get; set; }
    public GameAction? Action { get; init; }
}
