using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>曹操·奸雄：受到伤害后，可以获得造成伤害的牌。</summary>
public sealed class JianxiongSkill : Skill
{
    public override string Name => "奸雄";

    public override IReadOnlyCollection<GameEventType> TriggerEvents => [GameEventType.Damaged];

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        owner.Id == gameEvent.Target?.Id &&
        gameEvent.CardId is { } cardId &&
        engine.State.ProcessingArea.Contains(cardId);

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var cardId = gameEvent.CardId!.Value;
        var accepted = await engine.AskYesNoAsync(
            owner,
            "奸雄：是否获得对你造成伤害的牌？",
            cancellationToken);
        if (!accepted)
        {
            return;
        }

        if (engine.State.ProcessingArea.Remove(cardId))
        {
            owner.Hand.Add(cardId);
            engine.State.Log.Add($"Player {owner.Id} uses [奸雄] to obtain card {cardId}.");
        }
    }
}
