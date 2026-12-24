using Sanguosha.Core.Cards;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.ViewAs;

/// <summary>卧龙诸葛亮·看破：你可以将一张黑色手牌当【无懈可击】使用。</summary>
public sealed class KanpoSkill : ViewAsSkill
{
    public override string Name => "看破";
    public override string Variant => "kanpo";

    public override bool CanConvertForResponse(
        GameEngine engine,
        PlayerState owner,
        CardInstance physicalCard,
        string responseCardId) =>
        responseCardId == "wuxie" && physicalCard.Color == CardColor.Black;
}
