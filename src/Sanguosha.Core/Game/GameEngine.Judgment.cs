using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    /// <summary>Resolves all delayed tricks in the player's judgment area. Later placements judge first.</summary>
    private async Task RunJudgmentPhaseAsync(PlayerState player, CancellationToken cancellationToken)
    {
        var judgmentStartEvent = new GameEvent
        {
            Type = GameEventType.JudgmentPhaseStart,
            Target = player,
        };
        await TriggerAsync(judgmentStartEvent, cancellationToken);
        if (judgmentStartEvent.Cancel)
        {
            return;
        }

        var pending = player.JudgmentArea.ToArray();
        var anyBlackJudgment = false;
        for (var index = pending.Length - 1; index >= 0; index--)
        {
            if (!player.Alive || State.Winner != GameWinner.None)
            {
                break;
            }

            var trickId = pending[index];
            if (!player.JudgmentArea.Remove(trickId))
            {
                continue;
            }

            State.ProcessingArea.Add(trickId);
            var trickDefinition = CardCatalog.Get(State.Card(trickId).DefinitionId);
            var nullified = await AskNullificationAsync(trickDefinition.Name, player, cancellationToken);
            DiscardProcessingAreaExcept(trickId);
            if (nullified)
            {
                State.Log.Add($"Player {player.Id}'s [{trickDefinition.Name}] is nullified by [无懈可击].");
                if (trickDefinition.Id == "shandian")
                {
                    if (!TryMoveLightning(player, trickId))
                    {
                        DiscardCardFromProcessing(trickId);
                    }
                }
                else
                {
                    DiscardCardFromProcessing(trickId);
                }

                continue;
            }

            if (!player.Alive || State.Winner != GameWinner.None)
            {
                DiscardCardFromProcessing(trickId);
                break;
            }

            var judgment = await JudgeAsync(player, cancellationToken, trickDefinition.Name);
            var judgedCard = State.Card(judgment.CardId);
            var effectiveSuit = GetEffectiveSuit(player, judgment.Suit);
            if (effectiveSuit.Color() == CardColor.Black)
            {
                anyBlackJudgment = true;
            }

            State.Log.Add(
                $"Player {player.Id} judges [{trickDefinition.Name}]: " +
                $"[{CardCatalog.Get(judgedCard.DefinitionId).Name}] {effectiveSuit} {judgment.Rank}.");

            switch (trickDefinition.Id)
            {
                case "lebu":
                    if (effectiveSuit != Suit.Heart)
                    {
                        player.SkipPlayPhase = true;
                    }

                    DiscardCardFromProcessing(trickId);
                    break;

                case "bingliang":
                    if (effectiveSuit != Suit.Club)
                    {
                        player.SkipDrawPhase = true;
                    }

                    DiscardCardFromProcessing(trickId);
                    break;

                case "shandian":
                {
                    var hits = effectiveSuit == Suit.Spade && judgment.Rank is >= 2 and <= 9;
                    // 闪电伤害结算期间可能触发其他判定（如刚烈/不屈），先将闪电判定牌移入弃牌堆。
                    DiscardJudgmentCardFromProcessing(player, judgment.CardId);
                    if (hits)
                    {
                        DiscardCardFromProcessing(trickId);
                        await DealDamageAsync(
                            sourceId: null,
                            targetId: player.Id,
                            amount: 3,
                            nature: DamageNature.Thunder,
                            cancellationToken: cancellationToken);
                    }
                    else if (!TryMoveLightning(player, trickId))
                    {
                        DiscardCardFromProcessing(trickId);
                    }

                    break;
                }

                default:
                    // Unknown delayed trick types are discarded rather than left in processing.
                    DiscardCardFromProcessing(trickId);
                    break;
            }

            // The judgment card itself enters the discard pile after this judgment (unless a future
            // skill removed it from processing first).
            DiscardJudgmentCardFromProcessing(player, judgment.CardId);
        }

        if (player.Alive && State.Winner == GameWinner.None)
        {
            await TriggerAsync(
                new GameEvent
                {
                    Type = GameEventType.JudgmentPhaseFinished,
                    Target = player,
                    NewBoolState = anyBlackJudgment,
                },
                cancellationToken);
        }
    }

    /// <summary>Reveals the top card of the draw pile as a judgment card. The card stays in processing until its caller discards it.</summary>
    internal Task<JudgmentResult> JudgeAsync(
        PlayerState subject,
        CancellationToken cancellationToken,
        string? reason = null) =>
        ExecuteAsync(new JudgeAction(subject.Id, reason), cancellationToken);

    /// <summary>格式化当前判定牌提示信息，供【鬼道】【鬼才】【极略·鬼才】【天妒】等询问前展示。</summary>
    internal string FormatJudgmentCardPrompt(GameEvent gameEvent)
    {
        if (gameEvent.CardId is not { } cardId || !State.Cards.TryGetValue(cardId, out var card))
        {
            return "当前判定牌";
        }

        var subject = gameEvent.Target;
        var effectiveSuit = subject is not null ? GetEffectiveSuit(subject, card.Suit) : card.Suit;
        var suitLabel = SuitLabel(effectiveSuit);
        var rankLabel = RankLabel(card.Rank);
        var cardName = CardCatalog.Get(card.DefinitionId).Name;
        var reason = (gameEvent.Action as JudgeAction)?.Reason ?? State.PendingJudgmentReason;
        var subjectPrefix = subject is not null ? $"{subject.Name} 的" : string.Empty;
        var reasonPrefix = string.IsNullOrEmpty(reason) ? "判定牌" : $"【{reason}】判定牌";
        return $"{subjectPrefix}{reasonPrefix}为 {suitLabel}{rankLabel}【{cardName}】";
    }

    /// <summary>从手牌（或允许时从装备区）打出改判牌并正确派发失牌/离场规则。</summary>
    internal bool RemoveCardForJudgmentReplacement(PlayerState owner, int cardId, bool allowEquipment)
    {
        if (owner.Hand.Contains(cardId))
        {
            RemoveHandCard(owner, cardId);
            return true;
        }

        if (allowEquipment)
        {
            foreach (var pair in owner.Equipment)
            {
                if (pair.Value == cardId)
                {
                    owner.Equipment.Remove(pair.Key);
                    OnEquipmentLost(owner, cardId);
                    return true;
                }
            }
        }

        return false;
    }

    private bool TryMoveLightning(PlayerState owner, int lightningCardId)
    {
        var candidates = owner.Alive
            ? AlivePlayersInActionOrderStartingFrom(owner.Id)
                .Where(player => player.Id != owner.Id)
                .Concat([owner])
            : AlivePlayersInActionOrderStartingFrom(owner.Id);

        foreach (var candidate in candidates)
        {
            if (candidate.JudgmentArea.Any(cardId =>
                    State.Card(cardId).DefinitionId == "shandian"))
            {
                continue;
            }

            if (State.ProcessingArea.Remove(lightningCardId))
            {
                candidate.JudgmentArea.Add(lightningCardId);
                State.Log.Add($"Lightning moves to player {candidate.Id}'s judgment area.");
                return true;
            }

            return false;
        }

        return false;
    }

    internal void DiscardCardFromProcessing(int cardId)
    {
        if (State.ProcessingArea.Remove(cardId))
        {
            State.DiscardPile.Add(cardId);
        }
    }

    private void DiscardProcessingAreaExcept(int keepCardId)
    {
        for (var i = State.ProcessingArea.Count - 1; i >= 0; i--)
        {
            var id = State.ProcessingArea[i];
            if (id == keepCardId)
            {
                continue;
            }

            State.ProcessingArea.RemoveAt(i);
            State.DiscardPile.Add(id);
        }
    }

    internal void DiscardJudgmentCardFromProcessing(PlayerState subject, int cardId)
    {
        if (State.ProcessingArea.Remove(cardId))
        {
            State.DiscardPile.Add(cardId);
            TriggerSync(new GameEvent
            {
                Type = GameEventType.AfterCardsMoved,
                Source = subject,
                CardIds = [cardId],
                Amount = 1,
                FromZone = CardZone.ProcessingArea,
                ToZone = CardZone.DiscardPile,
                MoveReason = CardMoveReason.Judge,
            });
        }
    }
}
