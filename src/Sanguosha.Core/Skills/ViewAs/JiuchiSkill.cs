using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.ViewAs;

/// <summary>董卓·酒池：你可以将一张黑桃手牌当【酒】使用。</summary>
public sealed class JiuchiSkill : ViewAsSkill
{
    public override string Name => "酒池";
    public override string Variant => "jiuchi";

    public override void AddPlayPhaseOptions(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition definition)
    {
        if (physicalCard.Suit == Suit.Spade && definition.Id != "jiu" && !owner.UsedJiuThisTurn)
        {
            GameEngine.AddJiuchiOptions(options, cardId);
        }
    }

    public override CardDefinition? ResolvePlayPhaseConversion(
        GameEngine engine,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition originalDefinition) =>
        physicalCard.Suit == Suit.Spade ? CardCatalog.Get("jiu") : null;
}
