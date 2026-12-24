using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.ViewAs;

/// <summary>神关羽·武神：锁定技，你的红桃手牌均视为【杀】；你使用红桃【杀】无距离限制。</summary>
public sealed class WushenSkill : ViewAsSkill
{
    public override string Name => "武神";
    public override string Variant => "wushen";

    public override void AddPlayPhaseOptions(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition definition)
    {
        if (physicalCard.Suit == Suit.Heart && !GameEngine.IsSlashDefinition(definition.Id))
        {
            engine.AddConvertedSlashOptions(options, owner, cardId, Variant, Name, ignoreDistance: true);
        }
    }

    public override CardDefinition? ResolvePlayPhaseConversion(
        GameEngine engine,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition originalDefinition) =>
        physicalCard.Suit == Suit.Heart ? CardCatalog.Get("sha") : null;

    public override bool CanConvertForResponse(
        GameEngine engine,
        PlayerState owner,
        CardInstance physicalCard,
        string responseCardId) =>
        responseCardId == "sha" && physicalCard.Suit == Suit.Heart;

    public override bool IgnoresSlashDistance(
        GameState state,
        PlayerState owner,
        CardInstance physicalCard) =>
        physicalCard.Suit == Suit.Heart;
}
