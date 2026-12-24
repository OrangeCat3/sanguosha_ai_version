using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Active;

/// <summary>夏侯渊·神速（简化版）：出牌阶段限一次，弃置一张装备牌，视为对一名其他角色使用【杀】。</summary>
public sealed class ShensuSkill : ActiveSkill
{
    public override string Name => "神速";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        owner.Equipment.Count > 0 &&
        engine.State.AlivePlayers.Any(candidate =>
            candidate.Id != owner.Id && !engine.IsKongchengProtected(candidate));

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "神速：弃置一张装备牌，视为对一名其他角色使用【杀】（简化版）";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteShensuAsync(owner, cancellationToken);
}

/// <summary>于吉·蛊惑：出牌阶段限一次，扣置一张手牌并声明一张基本牌或普通锦囊牌（其他角色可质疑）。</summary>
public sealed class GuhuoSkill : ActiveSkill
{
    public override string Name => "蛊惑";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) && owner.Hand.Count > 0;

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "蛊惑：扣置一张手牌并声明一张基本牌或普通锦囊牌（其他角色可质疑）";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteGuhuoAsync(owner, cancellationToken);
}
