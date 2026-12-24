using Sanguosha.Core.Actions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>张春华·绝情：锁定技，你即将造成的伤害均视为失去体力。</summary>
public sealed class JueqingSkill : Skill
{
    public override string Name => "绝情";

    public override int Priority => 10;

    public override IReadOnlyCollection<GameEventType> TriggerEvents => [GameEventType.BeforeDamage];

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        gameEvent.Source?.Id == owner.Id &&
        gameEvent.Target is { Alive: true } &&
        gameEvent.Amount > 0;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var target = gameEvent.Target!;
        var amount = gameEvent.Amount;
        gameEvent.Cancel = true;
        engine.State.Log.Add($"Player {owner.Id}'s [绝情] turns {amount} damage to player {target.Id} into HP loss.");
        await engine.ExecuteAsync(new LoseHpAction(target.Id, amount, owner.Id), cancellationToken);
    }
}
