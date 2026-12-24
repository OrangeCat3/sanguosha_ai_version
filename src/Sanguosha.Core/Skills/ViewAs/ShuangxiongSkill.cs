using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.ViewAs;

/// <summary>颜良&amp;文丑·双雄：摸牌阶段可改为判定并获得判定牌；本回合你可以将与判定牌颜色不同的手牌当【决斗】使用。</summary>
public sealed class ShuangxiongSkill : ViewAsSkill
{
    private static readonly GameEventType[] Events = [GameEventType.DrawPhase];

    public override string Name => "双雄";
    public override string Variant => "shuangxiong";
    public override int Priority => 10;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) && !gameEvent.Cancel;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (await engine.TryUseShuangxiongAsync(owner, cancellationToken))
        {
            gameEvent.Cancel = true;
        }
    }

    public override void AddPlayPhaseOptions(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition definition)
    {
        if (definition.Id != "juedou" && IsOppositeColor(owner, physicalCard))
        {
            engine.AddShuangxiongOptions(options, owner, cardId);
        }
    }

    public override CardDefinition? ResolvePlayPhaseConversion(
        GameEngine engine,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition originalDefinition) =>
        IsOppositeColor(owner, physicalCard) ? CardCatalog.Get("juedou") : null;

    private static bool IsOppositeColor(PlayerState owner, CardInstance physicalCard) =>
        (owner.Flags.Contains("双雄红") && physicalCard.Color == CardColor.Black) ||
        (owner.Flags.Contains("双雄黑") && physicalCard.Color == CardColor.Red);
}
