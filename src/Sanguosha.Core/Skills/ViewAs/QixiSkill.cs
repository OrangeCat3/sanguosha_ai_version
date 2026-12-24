using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.ViewAs;

/// <summary>甘宁·奇袭：出牌阶段，你可以将一张黑色牌当【过河拆桥】使用。</summary>
public sealed class QixiSkill : ViewAsSkill
{
    public override string Name => "奇袭";
    public override string Variant => "qixi";

    public override void AddPlayPhaseOptions(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition definition)
    {
        if (physicalCard.Color == CardColor.Black)
        {
            engine.AddQixiOptions(options, owner, cardId);
        }
    }

    public override CardDefinition? ResolvePlayPhaseConversion(
        GameEngine engine,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition originalDefinition) =>
        physicalCard.Color == CardColor.Black ? CardCatalog.Get("guohe") : null;
}
