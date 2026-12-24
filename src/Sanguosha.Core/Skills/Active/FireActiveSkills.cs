using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Active;

/// <summary>典韦·强袭：出牌阶段限一次，失去 1 点体力或弃置武器牌，对攻击范围内一名角色造成 1 点伤害。</summary>
public sealed class QiangxiSkill : ActiveSkill
{
    public override string Name => "强袭";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        engine.State.AlivePlayers.Any(candidate =>
            candidate.Id != owner.Id &&
            DistanceCalculator.Distance(engine.State, owner.Id, candidate.Id) <=
            DistanceCalculator.AttackRange(engine.State, owner.Id));

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "强袭：失去 1 点体力或弃置武器牌，对攻击范围内一名角色造成 1 点伤害";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteQiangxiAsync(owner, cancellationToken);
}

/// <summary>荀彧·驱虎：出牌阶段限一次，与一名体力值大于你的角色拼点。</summary>
public sealed class QuhuSkill : ActiveSkill
{
    public override string Name => "驱虎";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        owner.Hand.Count > 0 &&
        engine.State.AlivePlayers.Any(candidate =>
            candidate.Id != owner.Id && candidate.Hand.Count > 0 && candidate.Hp > owner.Hp);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "驱虎：与一名体力值大于你的角色拼点";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteQuhuAsync(owner, cancellationToken);
}

/// <summary>太史慈·天义：出牌阶段限一次，与一名角色拼点。</summary>
public sealed class TianyiSkill : ActiveSkill
{
    public override string Name => "天义";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        owner.Hand.Count > 0 &&
        engine.State.AlivePlayers.Any(candidate => candidate.Id != owner.Id && candidate.Hand.Count > 0);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "天义：与一名角色拼点（简化：赢则本回合可额外使用一张杀且无距离限制，没赢则本回合不能使用杀）";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteTianyiAsync(owner, cancellationToken);
}
