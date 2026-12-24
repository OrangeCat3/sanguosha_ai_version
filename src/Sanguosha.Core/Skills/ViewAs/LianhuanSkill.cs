using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.ViewAs;

/// <summary>庞统·连环：你可以将一张梅花手牌当【铁索连环】使用或重铸。</summary>
public sealed class LianhuanSkill : ViewAsSkill
{
    public override string Name => "连环";
    public override string Variant => "lianhuan";

    public override void AddPlayPhaseOptions(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition definition)
    {
        if (physicalCard.Suit == Suit.Club && definition.Id != "tiesuo")
        {
            engine.AddLianhuanOptions(options, owner, cardId);
        }
    }

    public override CardDefinition? ResolvePlayPhaseConversion(
        GameEngine engine,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition originalDefinition) =>
        physicalCard.Suit == Suit.Club ? CardCatalog.Get("tiesuo") : null;
}
