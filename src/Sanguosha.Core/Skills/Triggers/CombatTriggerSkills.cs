using Sanguosha.Core.Actions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Triggers;

/// <summary>神吕布·狂暴：锁定技，游戏开始时你获得 2 枚“暴怒”标记；当你造成或受到 1 点伤害后，你获得 1 枚“暴怒”标记。</summary>
public sealed class KuangbaoSkill : Skill
{
    private static readonly GameEventType[] Events =
    [
        GameEventType.GameStart,
        GameEventType.DamageDealt,
        GameEventType.Damaged,
    ];

    public override string Name => "狂暴";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent)
    {
        if (gameEvent.Type == GameEventType.GameStart)
        {
            return owner.Alive;
        }

        return gameEvent.Amount > 0 &&
               (gameEvent.Type == GameEventType.DamageDealt
                   ? ReferenceEquals(gameEvent.Source, owner) &&
                     (gameEvent.Target is null || gameEvent.Target.Id != owner.Id)
                   : ReferenceEquals(gameEvent.Target, owner));
    }

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (gameEvent.Type == GameEventType.GameStart)
        {
            owner.RageMarks = 2;
            return;
        }

        await engine.ExecuteAsync(new ChangeMarkAction(owner.Id, MarkKind.Rage, gameEvent.Amount), cancellationToken);
        var reason = gameEvent.Type == GameEventType.DamageDealt ? "dealt damage" : "took damage";
        engine.State.Log.Add($"Player {owner.Id} gains {gameEvent.Amount} [暴怒] mark(s) from [狂暴] ({reason}).");
    }
}

/// <summary>陈宫·智迟：锁定技，当你于回合外受到伤害后，本回合【杀】和普通锦囊牌对你无效。</summary>
public sealed class ZhichiSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.Damaged];

    public override string Name => "智迟";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        owner.Id != engine.State.CurrentPlayerId;

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        owner.Flags.Add("智迟");
        engine.State.Log.Add($"Player {owner.Id}'s [智迟] activates for the rest of this turn.");
        return Task.CompletedTask;
    }
}
