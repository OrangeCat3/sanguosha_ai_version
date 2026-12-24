using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>司马懿·反馈：受到伤害后，可以获得伤害来源的一张牌。</summary>
public sealed class FankuiSkill : Skill
{
    public override string Name => "反馈";

    public override IReadOnlyCollection<GameEventType> TriggerEvents => [GameEventType.Damaged];

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        owner.Id == gameEvent.Target?.Id &&
        gameEvent.Source is { Alive: true } source &&
        source.Id != owner.Id &&
        (source.Hand.Count > 0 || source.Equipment.Count > 0 || source.JudgmentArea.Count > 0);

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var source = gameEvent.Source!;
        var use = await engine.AskYesNoAsync(
            owner,
            $"反馈：是否获得伤害来源 {source.Name} 的一张牌？",
            cancellationToken);
        if (!use)
        {
            return;
        }

        var selected = await engine.AskTargetCardAsync(owner, source, cancellationToken);
        var cardId = engine.TakeTargetCard(source, selected);
        owner.Hand.Add(cardId);
        engine.State.Log.Add(
            $"Player {owner.Id} uses [反馈] to obtain card {cardId} from player {source.Id}.");
    }
}
