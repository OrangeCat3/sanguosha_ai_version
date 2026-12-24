using Sanguosha.Core.Actions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Modifiers;

/// <summary>马超/庞德·马术：锁定技，你计算与其他角色的距离 -1。</summary>
public sealed class MashuSkill : RuleModifierSkill
{
    public override string Name => "马术";

    public override int GetDistanceFromModifier(GameState state, PlayerState owner, PlayerState target) => -1;
}

/// <summary>神曹操·飞影：锁定技，其他角色计算与你的距离 +1。</summary>
public sealed class FeiyingSkill : RuleModifierSkill
{
    public override string Name => "飞影";

    public override int GetDistanceToModifier(GameState state, PlayerState owner, PlayerState source) => 1;
}

/// <summary>邓艾·屯田：回合外失去牌时即时判定（同步失牌路径在回合边界兜底结算），非红桃置为“田”；计算与其他角色的距离 -X（X 为“田”牌数）。</summary>
public sealed class TuntianSkill : RuleModifierSkill
{
    private static readonly GameEventType[] Events =
    [
        GameEventType.AfterCardsMoved,
        GameEventType.TurnStart,
    ];

    public override string Name => "屯田";
    public override int Priority => 5;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override int GetDistanceFromModifier(GameState state, PlayerState owner, PlayerState target) =>
        -owner.TianCards.Count;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent)
    {
        if (gameEvent.Type == GameEventType.AfterCardsMoved)
        {
            return owner.Alive &&
                   engine.State.Winner == GameWinner.None &&
                   ReferenceEquals(gameEvent.Source, owner) &&
                   gameEvent.FromZone is CardZone.Hand or CardZone.Equipment or CardZone.MuniuCards &&
                   gameEvent.Amount > 0 &&
                   engine.State.CurrentPlayerId != owner.Id;
        }

        return gameEvent.Type == GameEventType.TurnStart &&
               owner.TuntianPending > 0 &&
               engine.State.Winner == GameWinner.None;
    }

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (gameEvent.Type == GameEventType.AfterCardsMoved)
        {
            if (gameEvent.IsSynchronous)
            {
                owner.TuntianPending += 1;
                return Task.CompletedTask;
            }

            return engine.ResolveSingleTuntianJudgmentAsync(owner, cancellationToken, askOptional: true);
        }

        return engine.ProcessPendingTuntianForPlayerAsync(owner, cancellationToken);
    }
}
