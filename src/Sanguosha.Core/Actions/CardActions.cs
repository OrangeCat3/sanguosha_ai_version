using Sanguosha.Core.Game;

namespace Sanguosha.Core.Actions;

/// <summary>
/// Takes <see cref="Count"/> cards from the top (or bottom) of the draw pile, automatically refilling
/// from the discard pile when <see cref="AutoRefill"/> is enabled, and optionally places them into
/// <see cref="DestinationZone"/>. Fires <see cref="GameEventType.BeforeTakeFromDrawPile"/> and
/// <see cref="GameEventType.AfterTakenFromDrawPile"/>.
/// </summary>
public sealed class TakeFromDrawPileAction : GameAction<IReadOnlyList<int>>
{
    public TakeFromDrawPileAction(
        int count,
        CardZone? destinationZone = null,
        int? destinationPlayerId = null,
        int? sourceId = null,
        CardMoveReason reason = CardMoveReason.Draw,
        bool fromBottom = false,
        bool autoRefill = true,
        bool throwIfExhausted = false)
    {
        if (count < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Take count must be non-negative.");
        }

        Count = count;
        DestinationZone = destinationZone;
        DestinationPlayerId = destinationPlayerId;
        SourceId = sourceId;
        Reason = reason;
        FromBottom = fromBottom;
        AutoRefill = autoRefill;
        ThrowIfExhausted = throwIfExhausted;
    }

    public override string ActionName => "TakeFromDrawPile";

    public int Count { get; internal set; }

    /// <summary>Optional target zone to place the taken cards into; null returns them detached for inspection/distribution.</summary>
    public CardZone? DestinationZone { get; }

    public int? DestinationPlayerId { get; }

    public int? SourceId { get; }

    public CardMoveReason Reason { get; }

    /// <summary>When true, takes cards from the bottom of the draw pile instead of the top.</summary>
    public bool FromBottom { get; }

    /// <summary>When true, shuffles the discard pile into the draw pile if the draw pile becomes empty.</summary>
    public bool AutoRefill { get; }

    /// <summary>When true, throws <see cref="GameRuleException"/> if no cards remain even after refilling.</summary>
    public bool ThrowIfExhausted { get; }

    public static TakeFromDrawPileAction ToProcessingArea(
        int count,
        int? sourceId = null,
        CardMoveReason reason = CardMoveReason.Reveal,
        bool throwIfExhausted = true) =>
        new(
            count,
            destinationZone: CardZone.ProcessingArea,
            destinationPlayerId: null,
            sourceId: sourceId,
            reason: reason,
            autoRefill: true,
            throwIfExhausted: throwIfExhausted);

    public static TakeFromDrawPileAction RevealTop(
        int count,
        int? sourceId = null,
        bool autoRefill = true,
        bool throwIfExhausted = false) =>
        new(
            count,
            destinationZone: null,
            destinationPlayerId: null,
            sourceId: sourceId,
            reason: CardMoveReason.Reveal,
            autoRefill: autoRefill,
            throwIfExhausted: throwIfExhausted);

    public static TakeFromDrawPileAction ToZone(
        int count,
        CardZone destinationZone,
        int? destinationPlayerId = null,
        int? sourceId = null,
        CardMoveReason reason = CardMoveReason.SpecialZone,
        bool autoRefill = true,
        bool throwIfExhausted = false) =>
        new(
            count,
            destinationZone: destinationZone,
            destinationPlayerId: destinationPlayerId,
            sourceId: sourceId,
            reason: reason,
            autoRefill: autoRefill,
            throwIfExhausted: throwIfExhausted);

    internal override async Task ExecuteCoreAsync(GameEngine engine, CancellationToken cancellationToken)
    {
        Result = await engine.ExecuteTakeFromDrawPileActionAsync(this, cancellationToken);
    }
}

/// <summary>
/// Draws <see cref="Count"/> cards from the draw pile into a player's hand, refilling from the
/// discard pile when necessary. Fires <see cref="GameEventType.BeforeDrawCards"/>,
/// <see cref="GameEventType.AfterCardsDrawn"/>, and <see cref="GameEventType.AfterCardsMoved"/>.
/// </summary>
public sealed class DrawCardsAction : GameAction<IReadOnlyList<int>>
{
    public DrawCardsAction(
        int playerId,
        int count,
        int? sourceId = null,
        CardMoveReason reason = CardMoveReason.Draw)
    {
        if (count < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Draw count must be non-negative.");
        }

        PlayerId = playerId;
        Count = count;
        SourceId = sourceId;
        Reason = reason;
    }

    public override string ActionName => "DrawCards";

    public int PlayerId { get; }

    public int Count { get; internal set; }

    public int? SourceId { get; }

    public CardMoveReason Reason { get; }

    internal override async Task ExecuteCoreAsync(GameEngine engine, CancellationToken cancellationToken)
    {
        Result = await engine.ExecuteDrawCardsActionAsync(this, cancellationToken);
    }
}

/// <summary>
/// Atomically moves a batch of cards between two zones in a single transaction, firing
/// <see cref="GameEventType.BeforeCardsMove"/> once before mutation and
/// <see cref="GameEventType.AfterCardsMoved"/> once after all cards in the batch have moved.
/// </summary>
public sealed class MoveCardsAction : GameAction<IReadOnlyList<int>>
{
    public MoveCardsAction(
        IReadOnlyList<int> cardIds,
        CardZone fromZone,
        CardZone toZone,
        int? fromPlayerId = null,
        int? toPlayerId = null,
        CardMoveReason reason = CardMoveReason.Unknown,
        bool preserveMuniuCards = false)
    {
        ArgumentNullException.ThrowIfNull(cardIds);

        CardIds = cardIds.ToArray();
        FromZone = fromZone;
        ToZone = toZone;
        FromPlayerId = fromPlayerId;
        ToPlayerId = toPlayerId;
        Reason = reason;
        PreserveMuniuCards = preserveMuniuCards;
    }

    public override string ActionName => "MoveCards";

    public IReadOnlyList<int> CardIds { get; }

    public CardZone FromZone { get; }

    public CardZone ToZone { get; }

    public int? FromPlayerId { get; }

    public int? ToPlayerId { get; }

    public CardMoveReason Reason { get; }

    /// <summary>When moving 【木牛流马】 between players, keeps its tucked cards intact.</summary>
    public bool PreserveMuniuCards { get; }

    public static MoveCardsAction DiscardFromHand(int playerId, IReadOnlyList<int> cardIds) =>
        new(
            cardIds,
            CardZone.Hand,
            CardZone.DiscardPile,
            fromPlayerId: playerId,
            toPlayerId: null,
            reason: CardMoveReason.Discard);

    public static MoveCardsAction GiveCards(
        int fromPlayerId,
        int toPlayerId,
        IReadOnlyList<int> cardIds,
        CardZone fromZone = CardZone.Hand) =>
        new(
            cardIds,
            fromZone,
            CardZone.Hand,
            fromPlayerId: fromPlayerId,
            toPlayerId: toPlayerId,
            reason: CardMoveReason.Give);

    public static MoveCardsAction MoveToZone(
        IReadOnlyList<int> cardIds,
        CardZone fromZone,
        CardZone toZone,
        int? fromPlayerId = null,
        int? toPlayerId = null,
        CardMoveReason reason = CardMoveReason.SpecialZone) =>
        new(cardIds, fromZone, toZone, fromPlayerId, toPlayerId, reason);

    internal override async Task ExecuteCoreAsync(GameEngine engine, CancellationToken cancellationToken)
    {
        Result = await engine.ExecuteMoveCardsActionAsync(this, cancellationToken);
    }
}
