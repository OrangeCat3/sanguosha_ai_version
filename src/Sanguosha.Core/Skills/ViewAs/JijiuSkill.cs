using Sanguosha.Core.Cards;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.ViewAs;

/// <summary>华佗·急救：你的回合外，你可以将一张红色牌当【桃】使用。</summary>
public sealed class JijiuSkill : ViewAsSkill
{
    public override string Name => "急救";
    public override string Variant => "jijiu";

    public override bool CanConvertForResponse(
        GameEngine engine,
        PlayerState owner,
        CardInstance physicalCard,
        string responseCardId) =>
        responseCardId == "tao" &&
        owner.Id != engine.State.CurrentPlayerId &&
        physicalCard.Color == CardColor.Red;
}
