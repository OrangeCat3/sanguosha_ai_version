using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.ViewAs;

/// <summary>赵云·龙胆：你可以将【杀】当【闪】、【闪】当【杀】使用或打出。</summary>
public sealed class LongdanSkill : ViewAsSkill
{
    public override string Name => "龙胆";
    public override string Variant => "longdan";

    public override void AddPlayPhaseOptions(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition definition)
    {
        if (definition.Id == "shan")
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
        originalDefinition.Id == "shan" ? CardCatalog.Get("sha") : null;

    public override bool CanConvertForResponse(
        GameEngine engine,
        PlayerState owner,
        CardInstance physicalCard,
        string responseCardId) =>
        responseCardId switch
        {
            "shan" => GameEngine.IsSlashDefinition(physicalCard.DefinitionId),
            "sha" => physicalCard.DefinitionId == "shan",
            _ => false,
        };
}
