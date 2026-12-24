using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Active;

/// <summary>鲁肃·缔盟：出牌阶段限一次，选择两名其他角色，弃置其手牌数之差张手牌，然后交换其手牌。</summary>
public sealed class DimengSkill : ActiveSkill
{
    public override string Name => "缔盟";

    public override bool CanUse(GameEngine engine, PlayerState owner)
    {
        if (owner.UsedSkillsThisTurn.Contains(Name))
        {
            return false;
        }

        var others = engine.State.AlivePlayers
            .Where(candidate => candidate.Id != owner.Id)
            .ToArray();
        for (var i = 0; i < others.Length; i++)
        {
            for (var j = i + 1; j < others.Length; j++)
            {
                if (Math.Abs(others[i].Hand.Count - others[j].Hand.Count) <= owner.Hand.Count)
                {
                    return true;
                }
            }
        }

        return false;
    }

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "缔盟：选择两名其他角色，弃置其手牌数之差张手牌，然后交换其手牌";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteDimengAsync(owner, cancellationToken);
}

/// <summary>贾诩·乱武（限定技）：令其他角色依次选择对最近角色使用【杀】或失去 1 点体力。</summary>
public sealed class LuanwuSkill : ActiveSkill
{
    public override string Name => "乱武";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.Flags.Contains("乱武已用") &&
        engine.State.AlivePlayers.Any(candidate => candidate.Id != owner.Id);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "乱武（限定技）：令其他角色依次选择对最近角色使用【杀】或失去 1 点体力";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteLuanwuAsync(owner, cancellationToken);
}
