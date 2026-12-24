using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>Base class for a skill implementation. Instances are stateless; state lives in GameState / PlayerState.</summary>
public abstract class Skill
{
    /// <summary>Chinese skill name, matching <see cref="Generals.GeneralDefinition.Skills"/>.</summary>
    public abstract string Name { get; }

    /// <summary>
    /// Execution priority when multiple skills trigger on the same <see cref="GameEventType"/>.
    /// Higher values run first; equal priorities follow seat order from the current player.
    /// </summary>
    public virtual int Priority => 0;

    /// <summary>
    /// Whether this skill may still trigger when its owner is the dead <see cref="GameEvent.Target"/>
    /// during <see cref="GameEventType.Death"/> or <see cref="GameEventType.AfterDeath"/> (e.g. 断肠/挥泪/武魂).
    /// </summary>
    public virtual bool TriggersWhenDead => false;

    public virtual IReadOnlyCollection<GameEventType> TriggerEvents => Array.Empty<GameEventType>();

    public virtual bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) => true;

    public virtual Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken) => Task.CompletedTask;
}
