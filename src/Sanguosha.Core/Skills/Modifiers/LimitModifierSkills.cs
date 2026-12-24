using Sanguosha.Core.Actions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Skills.Modifiers;

/// <summary>张飞·咆哮：锁定技，出牌阶段你使用【杀】无次数限制。</summary>
public sealed class PaoxiaoSkill : RuleModifierSkill
{
    public override string Name => "咆哮";

    public override bool IgnoresSlashLimit(GameState state, PlayerState owner) => true;
}

/// <summary>黄月英·奇才：锁定技，你使用锦囊牌无距离限制。</summary>
public sealed class QicaiSkill : RuleModifierSkill
{
    public override string Name => "奇才";

    public override bool IgnoresTrickDistance(GameState state, PlayerState owner) => true;
}

/// <summary>神赵云·绝境：锁定技，你的手牌上限 +2；当你进入或脱离濒死状态时，你摸一张牌。</summary>
public sealed class JuejingSkill : RuleModifierSkill
{
    private static readonly GameEventType[] Events =
    [
        GameEventType.DyingStart,
        GameEventType.DyingFinished,
    ];

    public override string Name => "绝境";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override int GetMaxHandCardsModifier(GameState state, PlayerState owner) => 2;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner);

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken) =>
        engine.ExecuteAsync(new DrawCardsAction(owner.Id, 1), cancellationToken);
}

/// <summary>袁绍·血裔：主公技，锁定技，场上每有一名其他群势力存活角色，你的手牌上限 +2。</summary>
public sealed class XueyiSkill : RuleModifierSkill
{
    public override string Name => "血裔";

    public override int GetMaxHandCardsModifier(GameState state, PlayerState owner)
    {
        if (!owner.IsLord)
        {
            return 0;
        }

        var otherQun = state.AlivePlayers.Count(candidate =>
            candidate.Id != owner.Id && candidate.Kingdom == Kingdom.Qun);
        return 2 * otherQun;
    }
}

/// <summary>吕蒙·克己：若你未于出牌阶段内使用或打出过【杀】，你可以跳过弃牌阶段。</summary>
public sealed class KejiSkill : RuleModifierSkill
{
    public override string Name => "克己";

    public override bool SkipsDiscardPhase(GameState state, PlayerState owner) =>
        state.ShaUsesThisPlayPhase == 0;
}
