using Sanguosha.Core.Cards;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Active;

/// <summary>邓艾·急袭：你可以将一张“田”当【顺手牵羊】使用。</summary>
public sealed class JixiSkill : ActiveSkill
{
    public override string Name => "急袭";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        owner.TianCards.Count > 0 &&
        engine.State.AlivePlayers.Any(candidate =>
            candidate.Id != owner.Id &&
            !candidate.Skills.Contains("谦逊") &&
            GameEngine.HasAnyZoneCards(candidate) &&
            DistanceCalculator.Distance(engine.State, owner.Id, candidate.Id) <= 1);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "急袭：将一张『田』当【顺手牵羊】使用";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteJixiAsync(owner, cancellationToken);
}

/// <summary>姜维·挑衅：出牌阶段限一次，令攻击范围内含有你的一名角色对你使用【杀】，否则你弃置其一张牌。</summary>
public sealed class TiaoxinSkill : ActiveSkill
{
    public override string Name => "挑衅";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        engine.State.AlivePlayers.Any(candidate =>
            candidate.Id != owner.Id &&
            DistanceCalculator.Distance(engine.State, candidate.Id, owner.Id) <=
            DistanceCalculator.AttackRange(engine.State, candidate.Id));

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "挑衅：令攻击范围内含有你的一名角色对你使用【杀】，或让你弃置其一张牌";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteTiaoxinAsync(owner, cancellationToken);
}

/// <summary>刘禅·放权：弃置一张手牌并结束出牌阶段，令一名其他角色获得一个额外回合。</summary>
public sealed class FangquanSkill : ActiveSkill
{
    public override string Name => "放权";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        owner.Hand.Count > 0 &&
        engine.State.AlivePlayers.Any(candidate => candidate.Id != owner.Id);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "放权：弃置一张手牌并结束出牌阶段，令一名其他角色获得一个额外回合";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteFangquanAsync(owner, cancellationToken);
}

/// <summary>张昭&amp;张纮·直谏：出牌阶段，你可以将手牌中的一张装备牌置入其他角色的空装备栏，然后摸一张牌。</summary>
public sealed class ZhijianSkill : ActiveSkill
{
    public override string Name => "直谏";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        owner.Hand.Any(cardId =>
        {
            var definition = CardCatalog.Get(engine.State.Card(cardId).DefinitionId);
            return definition.Category == CardCategory.Equipment &&
                   definition.EquipSlot is { } slot &&
                   engine.State.AlivePlayers.Any(candidate =>
                       candidate.Id != owner.Id && !candidate.Equipment.ContainsKey(slot));
        });

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "直谏：将一张装备牌置入其他角色的空装备栏，然后摸一张牌";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteZhijianAsync(owner, cancellationToken);
}
