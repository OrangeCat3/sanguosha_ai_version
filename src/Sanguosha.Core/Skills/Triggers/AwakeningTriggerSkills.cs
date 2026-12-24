using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Triggers;

/// <summary>姜维·志继：觉醒技，准备阶段若你没有手牌，你减 1 点体力上限并获得【观星】。</summary>
public sealed class ZhijiSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.PreparePhaseStart];

    public override string Name => "志继";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        !owner.Flags.Contains("志继已觉醒") &&
        owner.Hand.Count == 0;

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        owner.Flags.Add("志继已觉醒");
        if (owner.MaxHp > 1)
        {
            owner.MaxHp--;
        }

        owner.Hp = Math.Min(owner.Hp, owner.MaxHp);
        if (!owner.Skills.Contains("观星"))
        {
            owner.Skills.Add("观星");
        }

        engine.State.Log.Add($"Player {owner.Id} awakens [志继]: -1 max HP and gains [观星].");
        return Task.CompletedTask;
    }
}

/// <summary>刘禅·若愚：主公技，觉醒技，准备阶段若你的体力值为全场最少，你加 1 点体力上限，回复 1 点体力，获得【激将】。</summary>
public sealed class RuoyuSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.PreparePhaseStart];

    public override string Name => "若愚";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        owner.IsLord &&
        !owner.Flags.Contains("若愚已觉醒") &&
        owner.Hp <= engine.State.AlivePlayers.Min(candidate => candidate.Hp);

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        owner.Flags.Add("若愚已觉醒");
        owner.MaxHp++;
        owner.Hp++;
        if (!owner.Skills.Contains("激将"))
        {
            owner.Skills.Add("激将");
        }

        engine.State.Log.Add($"Player {owner.Id} awakens [若愚]: +1 max HP, +1 HP and gains [激将].");
        return Task.CompletedTask;
    }
}

/// <summary>孙策·魂姿：觉醒技，准备阶段若你的体力值不大于 1，你减 1 点体力上限，获得【英姿】和【英魂】。</summary>
public sealed class HunziSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.PreparePhaseStart];

    public override string Name => "魂姿";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        !owner.Flags.Contains("魂姿已觉醒") &&
        owner.Hp <= 1;

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        owner.Flags.Add("魂姿已觉醒");
        if (owner.MaxHp > 1)
        {
            owner.MaxHp--;
        }

        owner.Hp = Math.Min(owner.Hp, owner.MaxHp);
        if (!owner.Skills.Contains("英姿"))
        {
            owner.Skills.Add("英姿");
        }

        if (!owner.Skills.Contains("英魂"))
        {
            owner.Skills.Add("英魂");
        }

        engine.State.Log.Add($"Player {owner.Id} awakens [魂姿]: -1 max HP and gains [英姿] [英魂].");
        return Task.CompletedTask;
    }
}

/// <summary>神司马懿·拜印：觉醒技，准备阶段若你拥有至少 4 枚“忍”标记，你减 1 点体力上限，获得【极略】。</summary>
public sealed class BaiyinSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.PreparePhaseStart];

    public override string Name => "拜印";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        !owner.Flags.Contains("拜印已觉醒") &&
        owner.RenMarks >= 4;

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        owner.Flags.Add("拜印已觉醒");
        if (owner.MaxHp > 1)
        {
            owner.MaxHp--;
        }

        owner.Hp = Math.Min(owner.Hp, owner.MaxHp);
        if (!owner.Skills.Contains("极略"))
        {
            owner.Skills.Add("极略");
        }

        engine.State.Log.Add($"Player {owner.Id} awakens [拜印]: -1 max HP and gains [极略].");
        return Task.CompletedTask;
    }
}

/// <summary>邓艾·凿险：觉醒技，准备阶段若你拥有至少 3 张“田”，你减 1 点体力上限，获得【急袭】。</summary>
public sealed class ZaoxianSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.PreparePhaseStart];

    public override string Name => "凿险";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        !owner.Flags.Contains("凿险已觉醒") &&
        owner.TianCards.Count >= 3;

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        owner.Flags.Add("凿险已觉醒");
        if (owner.MaxHp > 1)
        {
            owner.MaxHp--;
        }

        owner.Hp = Math.Min(owner.Hp, owner.MaxHp);
        if (!owner.Skills.Contains("急袭"))
        {
            owner.Skills.Add("急袭");
        }

        engine.State.Log.Add($"Player {owner.Id} awakens [凿险]: -1 max HP and gains [急袭].");
        return Task.CompletedTask;
    }
}
