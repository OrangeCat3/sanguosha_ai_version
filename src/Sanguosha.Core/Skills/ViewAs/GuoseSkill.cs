using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.ViewAs;

/// <summary>大乔·国色：出牌阶段，你可以将一张方块牌当【乐不思蜀】使用。</summary>
public sealed class GuoseSkill : ViewAsSkill
{
    public override string Name => "国色";
    public override string Variant => "guose";

    public override void AddPlayPhaseOptions(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition definition)
    {
        if (physicalCard.Suit == Suit.Diamond)
        {
            engine.AddGuoseOptions(options, owner, cardId);
        }
    }

    public override CardDefinition? ResolvePlayPhaseConversion(
        GameEngine engine,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition originalDefinition) =>
        physicalCard.Suit == Suit.Diamond ? CardCatalog.Get("lebu") : null;
}
