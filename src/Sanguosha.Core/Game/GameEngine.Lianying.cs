using Sanguosha.Core.Actions;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    /// <summary>Returns cards usable/playable as hand cards: hand plus cards tucked under 【木牛流马】.</summary>
    internal static IEnumerable<int> GetUsableHandAndMuniuCards(PlayerState player) =>
        player.MuniuCards.Count == 0 ? player.Hand : player.Hand.Concat(player.MuniuCards);

    /// <summary>Hand-card removal hook. Routes loss events through AfterCardsMoved so 连营/伤逝/屯田 stay consistent.</summary>
    internal bool RemoveHandCard(PlayerState player, int cardId)
    {
        if (player.Hand.Remove(cardId))
        {
            TriggerSync(new GameEvent
            {
                Type = GameEventType.AfterCardsMoved,
                Source = player,
                CardIds = [cardId],
                Amount = 1,
                FromZone = CardZone.Hand,
                ToZone = CardZone.ProcessingArea,
                MoveReason = CardMoveReason.Unknown,
            });
            return true;
        }

        if (player.MuniuCards.Remove(cardId))
        {
            TriggerSync(new GameEvent
            {
                Type = GameEventType.AfterCardsMoved,
                Source = player,
                CardIds = [cardId],
                Amount = 1,
                FromZone = CardZone.MuniuCards,
                ToZone = CardZone.ProcessingArea,
                MoveReason = CardMoveReason.Unknown,
            });
            return true;
        }

        return false;
    }

    private bool RemoveHandCardAt(PlayerState player, int index)
    {
        if (index < 0 || index >= player.Hand.Count)
        {
            return false;
        }

        var cardId = player.Hand[index];
        player.Hand.RemoveAt(index);
        TriggerSync(new GameEvent
        {
            Type = GameEventType.AfterCardsMoved,
            Source = player,
            CardIds = [cardId],
            Amount = 1,
            FromZone = CardZone.Hand,
            ToZone = CardZone.ProcessingArea,
            MoveReason = CardMoveReason.Unknown,
        });
        return true;
    }

    private void ClearHandCards(PlayerState player)
    {
        if (player.Hand.Count == 0)
        {
            return;
        }

        var removed = player.Hand.ToArray();
        player.Hand.Clear();
        TriggerSync(new GameEvent
        {
            Type = GameEventType.AfterCardsMoved,
            Source = player,
            CardIds = removed,
            Amount = removed.Length,
            FromZone = CardZone.Hand,
            ToZone = CardZone.ProcessingArea,
            MoveReason = CardMoveReason.Unknown,
        });
    }
}
