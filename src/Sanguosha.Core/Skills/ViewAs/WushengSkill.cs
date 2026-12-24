using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.ViewAs;

/// <summary>关羽·武圣：你可以将一张红色牌当【杀】使用或打出。</summary>
public sealed class WushengSkill : ViewAsSkill
{
    public override string Name => "武圣";
    public override string Variant => "wusheng";

    public override void AddPlayPhaseOptions(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition definition)
    {
        if (physicalCard.Color == CardColor.Red && !GameEngine.IsSlashDefinition(definition.Id))
        {
            engine.AddConvertedSlashOptions(options, owner, cardId, Variant, Name);
        }
    }

    public override CardDefinition? ResolvePlayPhaseConversion(
        GameEngine engine,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition originalDefinition) =>
        physicalCard.Color == CardColor.Red ? CardCatalog.Get("sha") : null;

    public override bool CanConvertForResponse(
        GameEngine engine,
        PlayerState owner,
        CardInstance physicalCard,
        string responseCardId) =>
        responseCardId == "sha" && physicalCard.Color == CardColor.Red;
}
