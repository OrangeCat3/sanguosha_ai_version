using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.ViewAs;

/// <summary>卧龙诸葛亮·火计：你可以将一张红色手牌当【火攻】使用。</summary>
public sealed class HuojiSkill : ViewAsSkill
{
    public override string Name => "火计";
    public override string Variant => "huoji";

    public override void AddPlayPhaseOptions(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition definition)
    {
        if (physicalCard.Color == CardColor.Red && definition.Id != "huogong")
        {
            engine.AddHuogongOptions(options, owner, cardId);
        }
    }

    public override CardDefinition? ResolvePlayPhaseConversion(
        GameEngine engine,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition originalDefinition) =>
        physicalCard.Color == CardColor.Red ? CardCatalog.Get("huogong") : null;
}
