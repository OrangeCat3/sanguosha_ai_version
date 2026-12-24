using Sanguosha.Core.Cards;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Modifiers;

/// <summary>小乔·红颜：锁定技，你的黑桃牌均视为红桃牌。</summary>
public sealed class HongyanSkill : RuleModifierSkill
{
    public override string Name => "红颜";

    public override Suit? ModifySuit(GameState state, PlayerState owner, Suit suit) =>
        suit == Suit.Spade ? Suit.Heart : null;
}

/// <summary>卧龙诸葛亮·八阵：锁定技，若你的装备区没有防具牌，视为你装备着【八卦阵】。</summary>
public sealed class BazhenSkill : RuleModifierSkill
{
    public override string Name => "八阵";

    public override string? GetVirtualArmorDefinitionId(GameState state, PlayerState owner) =>
        "bagua";
}

/// <summary>贾诩·完杀：锁定技，你的回合内，除濒死角色与你外，其他角色不能使用【桃】进行濒死救援。</summary>
public sealed class WanshaSkill : RuleModifierSkill
{
    public override string Name => "完杀";

    public override bool ProhibitsDyingRescue(
        GameState state,
        PlayerState owner,
        PlayerState dying,
        PlayerState rescuer) =>
        owner.Alive &&
        owner.Id == state.CurrentPlayerId &&
        rescuer.Id != dying.Id &&
        rescuer.Id != owner.Id;
}

/// <summary>高顺·禁酒：锁定技，你的【酒】均视为【杀】。</summary>
public sealed class JinjiuSkill : RuleModifierSkill
{
    public override string Name => "禁酒";

    public override string? ModifyCardDefinitionId(
        GameState state,
        PlayerState owner,
        CardInstance card,
        string definitionId) =>
        definitionId == "jiu" ? "sha" : null;
}
