using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Triggers;

/// <summary>蔡文姬·断肠：锁定技，当你死亡时，杀死你的角色失去其所有武将技能。</summary>
public sealed class DuanchangSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.AfterDeath];

    public override string Name => "断肠";
    public override int Priority => 10;
    public override bool TriggersWhenDead => true;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        gameEvent.Source is { Alive: true };

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var killer = gameEvent.Source!;
        killer.Skills.Clear();
        engine.State.Log.Add($"Player {killer.Id} loses all skills from [断肠].");
        return Task.CompletedTask;
    }
}

/// <summary>马谡·挥泪：锁定技，当你死亡时，杀死你的角色弃置其所有手牌和装备牌。</summary>
public sealed class HuileiSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.AfterDeath];

    public override string Name => "挥泪";
    public override int Priority => 8;
    public override bool TriggersWhenDead => true;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        gameEvent.Source is { Alive: true } killer &&
        killer.Id != owner.Id;

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var killer = gameEvent.Source!;
        engine.State.Log.Add($"Player {killer.Id} discards all hand and equipment cards from [挥泪].");
        engine.DiscardHandAndEquipment(killer);
        return Task.CompletedTask;
    }
}

/// <summary>神关羽·武魂：锁定技，受到伤害后伤害来源获得等量“梦魇”标记；死亡时令梦魇最多者判定，非桃/桃园则立刻死亡。</summary>
public sealed class WuhunSkill : Skill
{
    private static readonly GameEventType[] Events =
    [
        GameEventType.DamageInflicted,
        GameEventType.AfterDeath,
    ];

    public override string Name => "武魂";
    public override int Priority => 5;
    public override bool TriggersWhenDead => true;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent)
    {
        if (!ReferenceEquals(gameEvent.Target, owner))
        {
            return false;
        }

        if (gameEvent.Type == GameEventType.DamageInflicted)
        {
            return gameEvent.Source is { Alive: true } source &&
                   source.Id != owner.Id &&
                   gameEvent.Amount > 0;
        }

        return gameEvent.Type == GameEventType.AfterDeath;
    }

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (gameEvent.Type == GameEventType.DamageInflicted)
        {
            var source = gameEvent.Source!;
            owner.MengyanMarks[source.Id] =
                owner.MengyanMarks.GetValueOrDefault(source.Id) + gameEvent.Amount;
            engine.State.Log.Add(
                $"Player {source.Id} gains {gameEvent.Amount} [梦魇] mark(s) from player {owner.Id}'s [武魂].");
            return Task.CompletedTask;
        }

        return engine.ExecuteWuhunDeathAsync(owner, cancellationToken);
    }
}

/// <summary>神司马懿·连破：当你杀死一名角色时，标记本回合结束后可获得一个额外回合。</summary>
public sealed class LianpoSkill : Skill
{
    private static readonly GameEventType[] Events =
    [
        GameEventType.AfterDeath,
        GameEventType.TurnEnd,
    ];

    public override string Name => "连破";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent)
    {
        if (!owner.Alive || engine.State.Winner != GameWinner.None)
        {
            return false;
        }

        return gameEvent.Type == GameEventType.AfterDeath
            ? ReferenceEquals(gameEvent.Source, owner)
            : owner.Flags.Contains("连破");
    }

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (gameEvent.Type == GameEventType.AfterDeath)
        {
            owner.Flags.Add("连破");
            engine.State.Log.Add($"Player {owner.Id} will take an extra turn from [连破].");
            return;
        }

        owner.Flags.Remove("连破");
        if (gameEvent.ExtraTurnPlayer is not null)
        {
            return;
        }

        var takeExtra = await engine.AskYesNoAsync(
            owner,
            "连破：你本回合杀死了角色，是否于此回合结束后获得一个额外的回合？",
            cancellationToken);
        if (takeExtra && owner.Alive && engine.State.Winner == GameWinner.None)
        {
            gameEvent.ExtraTurnPlayer = owner;
            engine.State.Log.Add($"Player {owner.Id} takes an extra turn from [连破].");
        }
    }
}
