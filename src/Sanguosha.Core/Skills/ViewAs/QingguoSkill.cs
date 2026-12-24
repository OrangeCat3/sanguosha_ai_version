using Sanguosha.Core.Cards;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.ViewAs;

/// <summary>甄姬·倾国：你可以将一张黑色手牌当【闪】使用或打出。</summary>
public sealed class QingguoSkill : ViewAsSkill
{
    public override string Name => "倾国";
    public override string Variant => "qingguo";

    public override bool CanConvertForResponse(
        GameEngine engine,
        PlayerState owner,
        CardInstance physicalCard,
        string responseCardId) =>
        responseCardId == "shan" && physicalCard.Color == CardColor.Black;
}
