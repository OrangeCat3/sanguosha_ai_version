using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.ViewAs;

/// <summary>神赵云·龙魂：红桃当【桃】、方块当【火杀】、梅花当【闪】、黑桃当【无懈可击】。</summary>
public sealed class LonghunSkill : ViewAsSkill
{
    public override string Name => "龙魂";
    public override string Variant => "longhun";

    public override void AddPlayPhaseOptions(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition definition)
    {
        if (physicalCard.Suit == Suit.Diamond && !GameEngine.IsSlashDefinition(definition.Id))
        {
            engine.AddConvertedSlashOptions(
                options, owner, cardId, Variant, Name, slashDefinitionId: "huosha");
        }
        else if (physicalCard.Suit == Suit.Heart &&
                 definition.Id != "tao" &&
                 owner.Hp < owner.MaxHp)
        {
            options.Add(GameEngine.CreateCardOption(
                cardId,
                CardCatalog.Get("tao"),
                [],
                "龙魂：将红桃牌当【桃】使用",
                variant: Variant));
        }
    }

    public override CardDefinition? ResolvePlayPhaseConversion(
        GameEngine engine,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition originalDefinition) =>
        physicalCard.Suit switch
        {
            Suit.Diamond => CardCatalog.Get("huosha"),
            Suit.Heart => CardCatalog.Get("tao"),
            _ => null,
        };

    public override bool CanConvertForResponse(
        GameEngine engine,
        PlayerState owner,
        CardInstance physicalCard,
        string responseCardId) =>
        responseCardId switch
        {
            "shan" => physicalCard.Suit == Suit.Club,
            "sha" => physicalCard.Suit == Suit.Diamond,
            "tao" => physicalCard.Suit == Suit.Heart,
            "wuxie" => physicalCard.Suit == Suit.Spade,
            _ => false,
        };
}
