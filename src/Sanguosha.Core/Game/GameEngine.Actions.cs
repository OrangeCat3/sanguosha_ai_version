using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    /// <summary>Upper bound on nested atomic actions (LIFO stack) to prevent infinite skill loops.</summary>
    public const int MaxActionDepth = 32;

    private int _actionDepth;

    /// <summary>Current atomic action nesting depth (0 when idle).</summary>
    public int ActionDepth => _actionDepth;

    /// <summary>
    /// Executes an atomic game action through the unified Before → Mutate → After → Invariants pipeline.
    /// Nested calls run on the call stack (LIFO) with recursion depth protection.
    /// </summary>
    public async Task ExecuteAsync(GameAction action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        cancellationToken.ThrowIfCancellationRequested();

        if (_actionDepth >= MaxActionDepth)
        {
            throw new GameRuleException(
                $"Atomic action recursion depth exceeded {MaxActionDepth} while executing '{action.ActionName}'.");
        }

        _actionDepth++;
        try
        {
            await action.ExecuteCoreAsync(this, cancellationToken);
        }
        finally
        {
            _actionDepth--;
        }
    }

    /// <summary>Executes a typed atomic game action and returns its result.</summary>
    public async Task<TResult> ExecuteAsync<TResult>(
        GameAction<TResult> action,
        CancellationToken cancellationToken = default)
    {
        await ExecuteAsync((GameAction)action, cancellationToken);
        return action.Result;
    }

    /// <summary>Async HP recovery entry point routed through <see cref="RecoverHpAction"/>.</summary>
    public Task<int> RecoverHpAsync(
        int targetId,
        int amount,
        int? sourceId = null,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(new RecoverHpAction(targetId, amount, sourceId), cancellationToken);

    internal async Task<IReadOnlyList<int>> ExecuteTakeFromDrawPileActionAsync(
        TakeFromDrawPileAction action,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (action.Count == 0)
        {
            return Array.Empty<int>();
        }

        var source = action.SourceId.HasValue ? State.Player(action.SourceId.Value) : null;
        var destinationOwner = action.DestinationPlayerId.HasValue
            ? State.Player(action.DestinationPlayerId.Value)
            : null;

        var beforeEvent = new GameEvent
        {
            Type = GameEventType.BeforeTakeFromDrawPile,
            Source = source,
            Target = destinationOwner ?? source,
            Amount = action.Count,
            FromZone = CardZone.DrawPile,
            ToZone = action.DestinationZone,
            MoveReason = action.Reason,
            Action = action,
        };
        await TriggerAsync(beforeEvent, cancellationToken);
        if (beforeEvent.Cancel || beforeEvent.Amount <= 0)
        {
            action.Canceled = beforeEvent.Cancel;
            return Array.Empty<int>();
        }

        action.Count = beforeEvent.Amount;
        var taken = PopCardsFromDrawPile(action, destinationOwner);
        if (taken.Count == 0)
        {
            return Array.Empty<int>();
        }

        await TriggerAsync(
            new GameEvent
            {
                Type = GameEventType.AfterTakenFromDrawPile,
                Source = source,
                Target = destinationOwner ?? source,
                CardIds = taken,
                Amount = taken.Count,
                FromZone = CardZone.DrawPile,
                ToZone = action.DestinationZone,
                MoveReason = action.Reason,
                Action = action,
            },
            cancellationToken);

        return taken;
    }

    internal IReadOnlyList<int> ExecuteTakeFromDrawPileSync(TakeFromDrawPileAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Count == 0)
        {
            action.Result = Array.Empty<int>();
            return action.Result;
        }

        var source = action.SourceId.HasValue ? State.Player(action.SourceId.Value) : null;
        var destinationOwner = action.DestinationPlayerId.HasValue
            ? State.Player(action.DestinationPlayerId.Value)
            : null;

        var beforeEvent = new GameEvent
        {
            Type = GameEventType.BeforeTakeFromDrawPile,
            Source = source,
            Target = destinationOwner ?? source,
            Amount = action.Count,
            FromZone = CardZone.DrawPile,
            ToZone = action.DestinationZone,
            MoveReason = action.Reason,
            IsSynchronous = true,
            Action = action,
        };
        TriggerSync(beforeEvent);
        if (beforeEvent.Cancel || beforeEvent.Amount <= 0)
        {
            action.Canceled = beforeEvent.Cancel;
            action.Result = Array.Empty<int>();
            return action.Result;
        }

        action.Count = beforeEvent.Amount;
        var taken = PopCardsFromDrawPile(action, destinationOwner);
        action.Result = taken;
        if (taken.Count > 0)
        {
            TriggerSync(new GameEvent
            {
                Type = GameEventType.AfterTakenFromDrawPile,
                Source = source,
                Target = destinationOwner ?? source,
                CardIds = taken,
                Amount = taken.Count,
                FromZone = CardZone.DrawPile,
                ToZone = action.DestinationZone,
                MoveReason = action.Reason,
                IsSynchronous = true,
                Action = action,
            });
        }

        return taken;
    }

    private List<int> PopCardsFromDrawPile(TakeFromDrawPileAction action, PlayerState? destinationOwner)
    {
        var taken = new List<int>(action.Count);
        for (var i = 0; i < action.Count; i++)
        {
            if (State.DrawPile.Count == 0 && action.AutoRefill)
            {
                RefillDrawPile();
            }

            if (State.DrawPile.Count == 0)
            {
                if (action.ThrowIfExhausted)
                {
                    throw new GameRuleException("Both the draw pile and the discard pile are empty.");
                }

                break;
            }

            var index = action.FromBottom ? State.DrawPile.Count - 1 : 0;
            var cardId = State.DrawPile[index];
            State.DrawPile.RemoveAt(index);
            if (action.DestinationZone is { } destZone)
            {
                AddCardToZone(destinationOwner, destZone, cardId);
            }

            taken.Add(cardId);
        }

        return taken;
    }

    internal async Task<IReadOnlyList<int>> ExecuteDrawCardsActionAsync(
        DrawCardsAction action,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var player = State.Player(action.PlayerId);
        var source = action.SourceId.HasValue ? State.Player(action.SourceId.Value) : null;

        if (action.Count == 0)
        {
            return Array.Empty<int>();
        }

        var beforeEvent = new GameEvent
        {
            Type = GameEventType.BeforeDrawCards,
            Source = source,
            Target = player,
            Amount = action.Count,
            FromZone = CardZone.DrawPile,
            ToZone = CardZone.Hand,
            MoveReason = action.Reason,
            Action = action,
        };
        await TriggerAsync(beforeEvent, cancellationToken);
        if (beforeEvent.Cancel || beforeEvent.Amount <= 0)
        {
            action.Canceled = beforeEvent.Cancel;
            return Array.Empty<int>();
        }

        action.Count = beforeEvent.Amount;
        var drawn = await ExecuteAsync(
            new TakeFromDrawPileAction(
                action.Count,
                destinationZone: CardZone.Hand,
                destinationPlayerId: action.PlayerId,
                sourceId: action.SourceId,
                reason: action.Reason,
                throwIfExhausted: true),
            cancellationToken);
        if (drawn.Count == 0)
        {
            return Array.Empty<int>();
        }

        var afterDrawnEvent = new GameEvent
        {
            Type = GameEventType.AfterCardsDrawn,
            Source = source,
            Target = player,
            CardIds = drawn,
            Amount = drawn.Count,
            FromZone = CardZone.DrawPile,
            ToZone = CardZone.Hand,
            MoveReason = action.Reason,
            Action = action,
        };
        await TriggerAsync(afterDrawnEvent, cancellationToken);

        var afterMovedEvent = new GameEvent
        {
            Type = GameEventType.AfterCardsMoved,
            Source = source,
            Target = player,
            CardIds = drawn,
            Amount = drawn.Count,
            FromZone = CardZone.DrawPile,
            ToZone = CardZone.Hand,
            MoveReason = action.Reason,
            Action = action,
        };
        await TriggerAsync(afterMovedEvent, cancellationToken);

        return drawn;
    }

    internal async Task<IReadOnlyList<int>> ExecuteMoveCardsActionAsync(
        MoveCardsAction action,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (action.CardIds.Count == 0)
        {
            return Array.Empty<int>();
        }

        var fromPlayer = action.FromPlayerId.HasValue ? State.Player(action.FromPlayerId.Value) : null;
        var toPlayer = action.ToPlayerId.HasValue ? State.Player(action.ToPlayerId.Value) : null;

        var beforeEvent = new GameEvent
        {
            Type = GameEventType.BeforeCardsMove,
            Source = fromPlayer,
            Target = toPlayer,
            CardIds = action.CardIds,
            Amount = action.CardIds.Count,
            FromZone = action.FromZone,
            ToZone = action.ToZone,
            MoveReason = action.Reason,
            Action = action,
        };
        await TriggerAsync(beforeEvent, cancellationToken);
        if (beforeEvent.Cancel)
        {
            action.Canceled = true;
            return Array.Empty<int>();
        }

        var effectiveIds = beforeEvent.CardIds ?? action.CardIds;
        if (effectiveIds.Count == 0)
        {
            return Array.Empty<int>();
        }

        var moved = new List<int>(effectiveIds.Count);
        List<int>? removedEquipIds = null;

        // 1. Batch remove from source zone first so empty-hand / batch-loss triggers observe final state.
        foreach (var cardId in effectiveIds)
        {
            if (TryRemoveCardFromZone(fromPlayer, action.FromZone, cardId))
            {
                moved.Add(cardId);
                if (action.FromZone == CardZone.Equipment)
                {
                    removedEquipIds ??= [];
                    removedEquipIds.Add(cardId);
                }
            }
        }

        if (moved.Count == 0)
        {
            return Array.Empty<int>();
        }

        // 2. Batch add to destination zone.
        foreach (var cardId in moved)
        {
            AddCardToZone(toPlayer, action.ToZone, cardId);
        }

        // 3. Equipment card-intrinsic side effects (e.g. 木牛流马 tucked cards, 白银狮子 heal).
        if (fromPlayer is not null && removedEquipIds is not null)
        {
            foreach (var equipId in removedEquipIds)
            {
                HandleEquipmentCardRuleOnLost(fromPlayer, equipId, preserveMuniuCards: action.PreserveMuniuCards);
            }
        }

        // 4. Single batch AfterCardsMoved event (drives 落英/屯田/伤逝/连营/枭姬 and any custom skills).
        var afterEvent = new GameEvent
        {
            Type = GameEventType.AfterCardsMoved,
            Source = fromPlayer,
            Target = toPlayer,
            CardIds = moved,
            Amount = moved.Count,
            FromZone = action.FromZone,
            ToZone = action.ToZone,
            MoveReason = action.Reason,
            Action = action,
        };
        await TriggerAsync(afterEvent, cancellationToken);

        return moved;
    }

    internal async Task ExecuteDealDamageActionAsync(
        DealDamageAction action,
        CancellationToken cancellationToken)
    {
        var target = State.Player(action.TargetId);
        if (!target.Alive || action.Amount == 0)
        {
            return;
        }

        PlayerState? source = action.SourceId.HasValue ? State.Player(action.SourceId.Value) : null;

        var beforeEvent = new GameEvent
        {
            Type = GameEventType.BeforeDamage,
            Source = source,
            Target = target,
            CardId = action.CausingCardId,
            Amount = action.Amount,
            Nature = action.Nature,
            IgnoreArmor = action.IgnoreArmor,
            Action = action,
        };
        await TriggerAsync(beforeEvent, cancellationToken);
        if (beforeEvent.Cancel || beforeEvent.Amount <= 0 || !target.Alive)
        {
            action.Canceled = beforeEvent.Cancel;
            return;
        }

        action.Amount = beforeEvent.Amount;
        action.IgnoreArmor = beforeEvent.IgnoreArmor;

        var modEvent = new GameEvent
        {
            Type = GameEventType.DamageMod,
            Source = source,
            Target = target,
            CardId = action.CausingCardId,
            Amount = action.Amount,
            Nature = action.Nature,
            IgnoreArmor = action.IgnoreArmor,
            Action = action,
        };
        await TriggerAsync(modEvent, cancellationToken);
        if (modEvent.Cancel || modEvent.Amount <= 0 || !target.Alive)
        {
            action.Canceled = modEvent.Cancel;
            return;
        }

        action.Amount = modEvent.Amount;
        action.IgnoreArmor = modEvent.IgnoreArmor;

        await ResolveDealDamageCoreAsync(
            action.SourceId,
            source,
            target,
            action.Amount,
            action.Nature,
            cancellationToken,
            action.CausingCardId,
            action.IgnoreArmor);
    }

    internal async Task ExecuteLoseHpActionAsync(
        LoseHpAction action,
        CancellationToken cancellationToken)
    {
        var player = State.Player(action.TargetId);
        if (!player.Alive || action.Amount <= 0)
        {
            return;
        }

        var source = action.SourceId.HasValue ? State.Player(action.SourceId.Value) : null;

        var beforeEvent = new GameEvent
        {
            Type = GameEventType.BeforeLoseHp,
            Source = source,
            Target = player,
            Amount = action.Amount,
            Action = action,
        };
        await TriggerAsync(beforeEvent, cancellationToken);
        if (beforeEvent.Cancel || beforeEvent.Amount <= 0 || !player.Alive)
        {
            action.Canceled = beforeEvent.Cancel;
            return;
        }

        action.Amount = beforeEvent.Amount;
        player.Hp -= action.Amount;
        State.Log.Add($"Player {player.Id} loses {action.Amount} HP; HP now {player.Hp}.");
        if (player.Hp <= 0)
        {
            await ResolveDyingAsync(player, action.SourceId, cancellationToken);
        }

        if (player.Alive)
        {
            await TriggerAsync(
                new GameEvent
                {
                    Type = GameEventType.AfterLoseHp,
                    Source = source,
                    Target = player,
                    Amount = action.Amount,
                    Action = action,
                },
                cancellationToken);
        }

        CheckVictory();
    }

    internal async Task<int> ExecuteRecoverHpActionAsync(
        RecoverHpAction action,
        CancellationToken cancellationToken)
    {
        var target = State.Player(action.TargetId);
        if (!target.Alive || action.Amount <= 0)
        {
            return 0;
        }

        var source = action.SourceId.HasValue ? State.Player(action.SourceId.Value) : null;

        var beforeEvent = new GameEvent
        {
            Type = GameEventType.BeforeRecoverHp,
            Source = source,
            Target = target,
            Amount = action.Amount,
            Action = action,
        };
        await TriggerAsync(beforeEvent, cancellationToken);
        if (beforeEvent.Cancel || beforeEvent.Amount <= 0 || !target.Alive)
        {
            action.Canceled = beforeEvent.Cancel;
            return 0;
        }

        action.Amount = beforeEvent.Amount;
        var recovered = ApplyRecoverHpCore(target, action.Amount);
        if (recovered > 0)
        {
            await TriggerAsync(
                new GameEvent
                {
                    Type = GameEventType.AfterRecoverHp,
                    Source = source,
                    Target = target,
                    Amount = recovered,
                    Action = action,
                },
                cancellationToken);
        }

        return recovered;
    }

    internal async Task<JudgmentResult> ExecuteJudgeActionAsync(
        JudgeAction action,
        CancellationToken cancellationToken)
    {
        var subject = State.Player(action.SubjectId);
        var taken = await ExecuteAsync(
            TakeFromDrawPileAction.ToProcessingArea(1, action.SubjectId, CardMoveReason.Judge, throwIfExhausted: true),
            cancellationToken);
        if (taken.Count == 0)
        {
            throw new GameRuleException("Judgment could not take a card from the draw pile.");
        }

        var cardId = taken[0];
        var initialCard = State.Card(cardId);
        var previousCardId = State.PendingJudgmentCardId;
        var previousPlayerId = State.PendingJudgmentPlayerId;
        var previousReason = State.PendingJudgmentReason;
        State.PendingJudgmentCardId = cardId;
        State.PendingJudgmentPlayerId = subject.Id;
        State.PendingJudgmentReason = action.Reason;

        // 翻开判定牌并立刻写入日志，确保客户端与玩家在【鬼道】【鬼才】等改判询问前先看到判定牌。
        State.Log.Add(
            $"Player {subject.Id} reveals judgment card " +
            $"[{CardCatalog.Get(initialCard.DefinitionId).Name}] {initialCard.Suit} {initialCard.Rank}.");

        try
        {
            var judgingEvent = new GameEvent
            {
                Type = GameEventType.Judging,
                Target = subject,
                CardId = cardId,
                Action = action,
            };
            await TriggerAsync(judgingEvent, cancellationToken);
            var finalCardId = judgingEvent.CardId ?? cardId;
            State.PendingJudgmentCardId = finalCardId;
            var finalCard = State.Card(finalCardId);
            if (finalCardId != cardId)
            {
                State.Log.Add(
                    $"Player {subject.Id} reveals judgment card " +
                    $"[{CardCatalog.Get(finalCard.DefinitionId).Name}] {finalCard.Suit} {finalCard.Rank}.");
            }

            var result = new JudgmentResult(finalCardId, finalCard.Suit, finalCard.Rank);
            await TriggerAsync(
                new GameEvent
                {
                    Type = GameEventType.JudgeFinished,
                    Target = subject,
                    CardId = finalCardId,
                    Action = action,
                },
                cancellationToken);

            return result;
        }
        finally
        {
            State.PendingJudgmentCardId = previousCardId;
            State.PendingJudgmentPlayerId = previousPlayerId;
            State.PendingJudgmentReason = previousReason;
        }
    }

    internal async Task<bool> ExecuteTurnOverActionAsync(
        TurnOverAction action,
        CancellationToken cancellationToken)
    {
        var target = State.Player(action.TargetId);
        if (!target.Alive)
        {
            return target.Flags.Contains("翻面");
        }

        var source = action.SourceId.HasValue ? State.Player(action.SourceId.Value) : null;
        bool isFaceDown;
        if (target.Flags.Contains("翻面"))
        {
            target.Flags.Remove("翻面");
            isFaceDown = false;
            State.Log.Add($"Player {target.Id} flips face up.");
        }
        else
        {
            target.Flags.Add("翻面");
            isFaceDown = true;
            State.Log.Add($"Player {target.Id} flips face down.");
        }

        await TriggerAsync(
            new GameEvent
            {
                Type = GameEventType.AfterTurnOver,
                Source = source,
                Target = target,
                NewBoolState = isFaceDown,
                Action = action,
            },
            cancellationToken);

        return isFaceDown;
    }

    internal async Task<bool> ExecuteChainActionAsync(
        ChainAction action,
        CancellationToken cancellationToken)
    {
        var target = State.Player(action.TargetId);
        if (!target.Alive)
        {
            return target.IsChained;
        }

        var source = action.SourceId.HasValue ? State.Player(action.SourceId.Value) : null;
        var nextState = action.TargetState ?? !target.IsChained;
        if (target.IsChained == nextState)
        {
            return target.IsChained;
        }

        target.IsChained = nextState;
        State.Log.Add(nextState
            ? $"Player {target.Id} becomes chained."
            : $"Player {target.Id} is unchained.");

        await TriggerAsync(
            new GameEvent
            {
                Type = GameEventType.AfterChainChanged,
                Source = source,
                Target = target,
                NewBoolState = nextState,
                Action = action,
            },
            cancellationToken);

        return nextState;
    }

    internal async Task<int> ExecuteChangeMarkActionAsync(
        ChangeMarkAction action,
        CancellationToken cancellationToken)
    {
        var owner = State.Player(action.OwnerId);
        var target = action.TargetPlayerId.HasValue ? State.Player(action.TargetPlayerId.Value) : owner;
        int result;

        switch (action.Mark)
        {
            case MarkKind.Ren:
                owner.RenMarks = Math.Max(0, owner.RenMarks + action.Delta);
                result = owner.RenMarks;
                break;

            case MarkKind.Rage:
                owner.RageMarks = Math.Max(0, owner.RageMarks + action.Delta);
                result = owner.RageMarks;
                break;

            case MarkKind.Mengyan:
            {
                var targetId = target.Id;
                var next = Math.Max(0, owner.MengyanMarks.GetValueOrDefault(targetId) + action.Delta);
                if (next == 0)
                {
                    owner.MengyanMarks.Remove(targetId);
                }
                else
                {
                    owner.MengyanMarks[targetId] = next;
                }

                result = next;
                break;
            }

            case MarkKind.Kuangfeng:
                if (action.Delta > 0)
                {
                    owner.KuangfengTargets.Add(target.Id);
                    result = 1;
                }
                else
                {
                    owner.KuangfengTargets.Remove(target.Id);
                    result = 0;
                }

                break;

            case MarkKind.Dawu:
                if (action.Delta > 0)
                {
                    owner.DawuTargets.Add(target.Id);
                    result = 1;
                }
                else
                {
                    owner.DawuTargets.Remove(target.Id);
                    result = 0;
                }

                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(action.Mark), action.Mark, "Unsupported mark kind.");
        }

        if (!string.IsNullOrEmpty(action.Reason))
        {
            State.Log.Add(
                $"Player {owner.Id} mark [{action.Mark}] delta {action.Delta:+#;-#;0} (now {result}) from [{action.Reason}].");
        }

        await TriggerAsync(
            new GameEvent
            {
                Type = GameEventType.AfterMarkChanged,
                Source = owner,
                Target = target,
                Mark = action.Mark,
                Amount = action.Delta,
                Action = action,
            },
            cancellationToken);

        return result;
    }

    internal async Task ExecuteKillPlayerActionAsync(
        KillPlayerAction action,
        CancellationToken cancellationToken)
    {
        var victim = State.Player(action.VictimId);
        if (!victim.Alive)
        {
            return;
        }

        var killer = action.KillerId.HasValue ? State.Player(action.KillerId.Value) : null;
        var beforeEvent = new GameEvent
        {
            Type = GameEventType.BeforeDeath,
            Source = killer,
            Target = victim,
            Action = action,
        };
        await TriggerAsync(beforeEvent, cancellationToken);
        if (beforeEvent.Cancel || !victim.Alive)
        {
            action.Canceled = beforeEvent.Cancel;
            return;
        }

        await ResolveKillPlayerCoreAsync(victim, action.KillerId, cancellationToken);
    }

    private bool TryRemoveCardFromZone(PlayerState? owner, CardZone zone, int cardId)
    {
        switch (zone)
        {
            case CardZone.DrawPile:
                return State.DrawPile.Remove(cardId);
            case CardZone.DiscardPile:
                return State.DiscardPile.Remove(cardId);
            case CardZone.ProcessingArea:
                return State.ProcessingArea.Remove(cardId);
            case CardZone.Hand:
                return RequireZoneOwner(owner, zone).Hand.Remove(cardId);
            case CardZone.JudgmentArea:
                return RequireZoneOwner(owner, zone).JudgmentArea.Remove(cardId);
            case CardZone.StarCards:
                return RequireZoneOwner(owner, zone).StarCards.Remove(cardId);
            case CardZone.BuquCards:
                return RequireZoneOwner(owner, zone).BuquCards.Remove(cardId);
            case CardZone.TianCards:
                return RequireZoneOwner(owner, zone).TianCards.Remove(cardId);
            case CardZone.MuniuCards:
                return RequireZoneOwner(owner, zone).MuniuCards.Remove(cardId);
            case CardZone.Equipment:
            {
                var p = RequireZoneOwner(owner, zone);
                foreach (var (slot, equippedId) in p.Equipment)
                {
                    if (equippedId == cardId)
                    {
                        p.Equipment.Remove(slot);
                        return true;
                    }
                }

                return false;
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(zone), zone, "Unsupported card zone.");
        }
    }

    private void AddCardToZone(PlayerState? owner, CardZone zone, int cardId)
    {
        switch (zone)
        {
            case CardZone.DrawPile:
                State.DrawPile.Add(cardId);
                break;
            case CardZone.DiscardPile:
                State.DiscardPile.Add(cardId);
                break;
            case CardZone.ProcessingArea:
                State.ProcessingArea.Add(cardId);
                break;
            case CardZone.Hand:
                RequireZoneOwner(owner, zone).Hand.Add(cardId);
                break;
            case CardZone.JudgmentArea:
                RequireZoneOwner(owner, zone).JudgmentArea.Add(cardId);
                break;
            case CardZone.StarCards:
                RequireZoneOwner(owner, zone).StarCards.Add(cardId);
                break;
            case CardZone.BuquCards:
                RequireZoneOwner(owner, zone).BuquCards.Add(cardId);
                break;
            case CardZone.TianCards:
                RequireZoneOwner(owner, zone).TianCards.Add(cardId);
                break;
            case CardZone.MuniuCards:
                RequireZoneOwner(owner, zone).MuniuCards.Add(cardId);
                break;
            case CardZone.Equipment:
            {
                var p = RequireZoneOwner(owner, zone);
                var def = CardCatalog.Get(State.Card(cardId).DefinitionId);
                if (def.EquipSlot is not { } slot)
                {
                    throw new GameRuleException($"Card {cardId} ({def.Name}) is not an equipment card.");
                }

                if (p.Equipment.TryGetValue(slot, out var oldCardId))
                {
                    p.Equipment.Remove(slot);
                    OnEquipmentLost(p, oldCardId);
                    State.DiscardPile.Add(oldCardId);
                }

                p.Equipment[slot] = cardId;
                break;
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(zone), zone, "Unsupported card zone.");
        }
    }

    private static PlayerState RequireZoneOwner(PlayerState? owner, CardZone zone) =>
        owner ?? throw new ArgumentException($"Card zone '{zone}' requires a player id.", nameof(owner));
}
