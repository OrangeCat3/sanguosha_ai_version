using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.ViewAs;

/// <summary>徐晃·断粮：你可以将一张黑色基本牌或黑色装备牌当【兵粮寸断】使用。</summary>
public sealed class DuanliangSkill : ViewAsSkill
{
    public override string Name => "断粮";
    public override string Variant => "duanliang";

    public override void AddPlayPhaseOptions(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition definition)
    {
        if (physicalCard.Color == CardColor.Black &&
            definition.Category is CardCategory.Basic or CardCategory.Equipment)
        {
            engine.AddDuanliangOptions(options, owner, cardId);
        }
    }

    public override CardDefinition? ResolvePlayPhaseConversion(
        GameEngine engine,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition originalDefinition) =>
        physicalCard.Color == CardColor.Black &&
        originalDefinition.Category is CardCategory.Basic or CardCategory.Equipment
            ? CardCatalog.Get("bingliang")
            : null;
}
