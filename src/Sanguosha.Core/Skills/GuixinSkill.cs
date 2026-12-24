using Sanguosha.Core.Actions;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>神曹操·归心：每受到 1 点伤害后，可获得每名其他角色区域里的一张牌，然后翻面。</summary>
public sealed class GuixinSkill : Skill
{
    public override string Name => "归心";

    public override IReadOnlyCollection<GameEventType> TriggerEvents => [GameEventType.Damaged];

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        owner.Alive &&
        owner.Id == gameEvent.Target?.Id &&
        gameEvent.Amount >= 1 &&
        engine.State.AlivePlayers.Any(candidate =>
            candidate.Id != owner.Id &&
            (candidate.Hand.Count > 0 || candidate.Equipment.Count > 0 || candidate.JudgmentArea.Count > 0));

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        for (var point = 1; point <= gameEvent.Amount; point++)
        {
            if (!owner.Alive)
            {
                break;
            }

            var hasTargetWithCards = engine.State.AlivePlayers.Any(candidate =>
                candidate.Id != owner.Id &&
                (candidate.Hand.Count > 0 || candidate.Equipment.Count > 0 || candidate.JudgmentArea.Count > 0));
            if (!hasTargetWithCards)
            {
                break;
            }

            var accepted = await engine.AskYesNoAsync(
                owner,
                $"归心：是否获得每名其他角色区域里的一张牌，然后翻面？（第 {point} 点伤害）",
                cancellationToken);
            if (!accepted)
            {
                continue;
            }

            var others = engine.AlivePlayersInActionOrderStartingFrom(owner.Id)
                .Where(candidate => candidate.Id != owner.Id)
                .ToArray();
            foreach (var other in others)
            {
                if (!owner.Alive || !other.Alive ||
                    (other.Hand.Count == 0 && other.Equipment.Count == 0 && other.JudgmentArea.Count == 0))
                {
                    continue;
                }

                var chosen = await engine.AskTargetCardAsync(owner, other, cancellationToken);
                if (!TryResolveTargetCard(other, chosen, out var cardId, out var fromZone))
                {
                    continue;
                }

                var moved = await engine.ExecuteAsync(
                    new MoveCardsAction(
                        [cardId],
                        fromZone,
                        CardZone.Hand,
                        fromPlayerId: other.Id,
                        toPlayerId: owner.Id,
                        reason: CardMoveReason.Steal),
                    cancellationToken);
                if (moved.Count > 0)
                {
                    engine.State.Log.Add(
                        $"Player {owner.Id} uses [归心] to obtain card {moved[0]} from player {other.Id}.");
                }
            }

            if (owner.Alive)
            {
                await engine.ExecuteAsync(new TurnOverAction(owner.Id, owner.Id), cancellationToken);
            }
        }
    }

    private static bool TryResolveTargetCard(
        PlayerState target,
        TargetCardOption option,
        out int cardId,
        out CardZone fromZone)
    {
        switch (option.Zone)
        {
            case TargetCardZone.Hand when option.Index >= 0 && option.Index < target.Hand.Count:
                cardId = target.Hand[option.Index];
                fromZone = CardZone.Hand;
                return true;

            case TargetCardZone.Equipment when option.EquipSlot is { } slot &&
                                               target.Equipment.TryGetValue(slot, out var equipId):
                cardId = equipId;
                fromZone = CardZone.Equipment;
                return true;

            case TargetCardZone.Judgment when option.Index >= 0 && option.Index < target.JudgmentArea.Count:
                cardId = target.JudgmentArea[option.Index];
                fromZone = CardZone.JudgmentArea;
                return true;

            default:
                cardId = -1;
                fromZone = CardZone.Hand;
                return false;
        }
    }
}
