using Sanguosha.Core.Cards;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Modifiers;

/// <summary>诸葛亮·空城：锁定技，若你没有手牌，你不能成为【杀】或【决斗】的目标。</summary>
public sealed class KongchengSkill : RuleModifierSkill
{
    public override string Name => "空城";

    public override bool ProhibitsTarget(
        GameState state,
        PlayerState owner,
        PlayerState user,
        CardDefinition cardDefinition,
        Suit? cardSuit) =>
        owner.Hand.Count == 0 &&
        cardDefinition.Id is "sha" or "sha_fire" or "sha_thunder" or "juedou";
}

/// <summary>陆逊·谦逊：锁定技，你不能成为【顺手牵羊】或【乐不思蜀】的目标。</summary>
public sealed class QianxunSkill : RuleModifierSkill
{
    public override string Name => "谦逊";

    public override bool ProhibitsTarget(
        GameState state,
        PlayerState owner,
        PlayerState user,
        CardDefinition cardDefinition,
        Suit? cardSuit) =>
        cardDefinition.Id is "shunshou" or "lebu";
}

/// <summary>贾诩·帷幕：锁定技，你不能成为黑色锦囊牌的目标。</summary>
public sealed class WeimuSkill : RuleModifierSkill
{
    public override string Name => "帷幕";

    public override bool ProhibitsTarget(
        GameState state,
        PlayerState owner,
        PlayerState user,
        CardDefinition cardDefinition,
        Suit? cardSuit) =>
        cardDefinition.Category is CardCategory.Trick or CardCategory.DelayedTrick &&
        cardSuit is Suit.Spade or Suit.Club;
}
