using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Generals;
using Sanguosha.Core.Skills;

namespace Sanguosha.Core.Game;

/// <summary>
/// Authoritative single-match rule engine. All mutations are serialized through this object.
/// The engine currently covers setup, phases, card play (杀/闪/桃 and a few simple cards),
/// damage/dying/death, and identity victory. Skill timing hooks are layered on top next.
/// </summary>
public sealed partial class GameEngine
{
    private readonly Dictionary<int, IPlayerAgent> _agents;
    private readonly int _luckCardCount;
    private bool _luckCardsOffered;
    private bool _matchStartTriggered;

    public GameEngine(GameSetup setup, IReadOnlyDictionary<int, IPlayerAgent> agents)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(agents);

        if (setup.Players.Count == 0)
        {
            throw new ArgumentException("At least one player is required.", nameof(setup));
        }

        if (setup.InitialHandSize < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(setup), "InitialHandSize must be non-negative.");
        }

        var random = new GameRandom(setup.Seed);

        Identity[] identities;
        if (setup.FixedIdentities is not null)
        {
            identities = setup.FixedIdentities.ToArray();
            ValidateFixedIdentities(identities, setup.Players.Count);
        }
        else
        {
            identities = IdentityDealer.Deal(setup.Players.Count, random);
        }

        var state = new GameState { Random = random, Mode = setup.Mode };
        var seenCardIds = new HashSet<int>();
        foreach (var card in setup.Deck)
        {
            if (!seenCardIds.Add(card.Id))
            {
                throw new ArgumentException($"Duplicate card instance id {card.Id}.", nameof(setup));
            }

            if (!CardCatalog.TryGet(card.DefinitionId, out _))
            {
                throw new ArgumentException($"Unknown card definition '{card.DefinitionId}' on card {card.Id}.", nameof(setup));
            }

            if (card.Rank is < 1 or > 13)
            {
                throw new ArgumentException($"Card {card.Id} has invalid rank {card.Rank}.", nameof(setup));
            }

            state.Cards.Add(card.Id, card);
        }

        for (var i = 0; i < setup.Players.Count; i++)
        {
            var seat = setup.Players[i];
            if (!GeneralCatalog.TryGet(seat.GeneralId, out var general) || general is null)
            {
                throw new ArgumentException($"Unknown general '{seat.GeneralId}' for seat {i}.", nameof(setup));
            }

            if (!agents.ContainsKey(i))
            {
                throw new ArgumentException($"No agent registered for player {i}.", nameof(agents));
            }

            var identity = identities[i];
            var maxHp = general.MaxHp + (identity == Identity.Lord && setup.Players.Count >= 5 ? 1 : 0);
            var playerState = new PlayerState
            {
                Id = i,
                Seat = i,
                Name = seat.Name,
                Identity = identity,
                IdentityRevealed = identity == Identity.Lord,
                GeneralId = general.Id,
                Kingdom = general.Kingdom,
                MaxHp = maxHp,
                Hp = maxHp,
            };
            foreach (var skill in general.Skills)
            {
                playerState.Skills.Add(skill);
            }

            state.Players.Add(playerState);
        }

        _agents = agents.ToDictionary(pair => pair.Key, pair => pair.Value);
        _luckCardCount = Math.Max(0, setup.LuckCardCount);
        State = state;

        TriggerSync(new GameEvent { Type = GameEventType.GameStart });

        foreach (var cardId in setup.Deck.Select(card => card.Id))
        {
            state.DrawPile.Add(cardId);
        }

        if (setup.ShuffleDeck)
        {
            state.Random.Shuffle(state.DrawPile);
        }

        for (var i = 0; i < setup.Players.Count; i++)
        {
            ExecuteTakeFromDrawPileSync(
                TakeFromDrawPileAction.ToZone(
                    setup.InitialHandSize,
                    CardZone.Hand,
                    destinationPlayerId: i,
                    sourceId: i,
                    reason: CardMoveReason.Draw,
                    throwIfExhausted: true));
        }

        TriggerSync(new GameEvent { Type = GameEventType.InitialHandsDealt });

        state.CurrentPlayerId = state.Lord.Id;
    }

    public GameState State { get; }

    /// <summary>The player whose turn the next <see cref="PlayTurnAsync"/> call will run.</summary>
    public PlayerState ActingPlayer => State.CurrentPlayer;

    /// <summary>Runs one complete turn for the current player, then passes to the next living seat.</summary>
    public async Task PlayTurnAsync(CancellationToken cancellationToken = default)
    {
        if (State.Winner != GameWinner.None)
        {
            return;
        }

        if (!State.AlivePlayers.Any())
        {
            throw new GameRuleException("No living player remains.");
        }

        if (!State.CurrentPlayer.Alive)
        {
            AdvanceToNextAlive();
        }

        if (!_luckCardsOffered)
        {
            await RunOpeningLuckCardsAsync(cancellationToken);
        }

        if (!_matchStartTriggered && State.Winner == GameWinner.None)
        {
            _matchStartTriggered = true;
            await TriggerAsync(new GameEvent { Type = GameEventType.MatchStart }, cancellationToken);
            if (State.Winner != GameWinner.None)
            {
                return;
            }
        }

        var player = State.CurrentPlayer;
        player.KuangfengTargets.Clear();
        player.DawuTargets.Clear();
        if (player.Flags.Remove("翻面"))
        {
            State.Log.Add($"Player {player.Id}'s turn is skipped because they are flipped face down.");
            AdvanceToNextAlive();
            return;
        }

        State.TurnNumber++;
        player.UsedJiuThisTurn = false;
        player.SlashDamageBonus = 0;
        player.SkipDrawPhase = false;
        player.SkipPlayPhase = false;
        player.UsedSkillsThisTurn.Clear();
        player.RendeGivenThisTurn = 0;
        State.Log.Add($"Turn {State.TurnNumber} starts: player {player.Id} ({player.Name}).");

        await TriggerAsync(
            new GameEvent
            {
                Type = GameEventType.TurnStart,
                Target = player,
            },
            cancellationToken);

        try
        {
            foreach (var phase in new[]
                     {
                         GamePhase.Prepare,
                         GamePhase.Judgment,
                         GamePhase.Draw,
                         GamePhase.Play,
                         GamePhase.Discard,
                         GamePhase.Finish,
                     })
            {
                if (!player.Alive || State.Winner != GameWinner.None)
                {
                    break;
                }

                await RunPhaseAsync(player, phase, cancellationToken);
            }
        }
        finally
        {
            State.Phase = GamePhase.None;
            player.Flags.Remove("裸衣");
            player.Flags.Remove("天义胜");
            player.Flags.Remove("天义败");
            player.Flags.Remove("双雄红");
            player.Flags.Remove("双雄黑");
            player.Flags.Remove("好施发动");
            player.Flags.Remove("无前");
            player.Flags.Remove("极略完杀");
            player.Flags.Remove("陷阵败");
            player.WuqianTargetId = null;
            player.XianzhenTargetId = null;
            foreach (var p in State.Players)
            {
                p.Flags.Remove("智迟");
            }
        }

        if (State.Winner == GameWinner.None)
        {
            var turnEndEvent = new GameEvent
            {
                Type = GameEventType.TurnEnd,
                Target = player,
            };
            await TriggerAsync(turnEndEvent, cancellationToken);

            // Clear any stale 连破 flag on dead players or players who lost the skill.
            foreach (var p in State.Players)
            {
                p.Flags.Remove("连破");
            }

            if (turnEndEvent.ExtraTurnPlayer is { Alive: true } extraPlayer &&
                State.Winner == GameWinner.None)
            {
                State.CurrentPlayerId = extraPlayer.Id;
                return;
            }
        }

        if (State.Winner == GameWinner.None && State.PendingExtraTurnPlayerId is { } extraTurnPlayerId)
        {
            State.PendingExtraTurnPlayerId = null;
            if (extraTurnPlayerId != player.Id && State.Player(extraTurnPlayerId).Alive)
            {
                State.CurrentPlayerId = extraTurnPlayerId;
                State.Log.Add($"Player {extraTurnPlayerId} takes an extra turn from [放权].");
                return;
            }
        }

        if (State.Winner == GameWinner.None)
        {
            AdvanceToNextAlive();
        }
    }

    /// <summary>
    /// Offers each living player their pre-match luck card (手气卡) redraw chances in seat order.
    /// Runs at most once per match; a no-op when <see cref="GameSetup.LuckCardCount"/> is zero.
    /// </summary>
    public async Task RunOpeningLuckCardsAsync(CancellationToken cancellationToken = default)
    {
        if (_luckCardsOffered)
        {
            return;
        }

        _luckCardsOffered = true;
        if (_luckCardCount <= 0 || State.Winner != GameWinner.None)
        {
            return;
        }

        foreach (var player in State.Players)
        {
            if (!player.Alive || player.Hand.Count == 0)
            {
                continue;
            }

            for (var remaining = _luckCardCount; remaining > 0; remaining--)
            {
                var request = new ChooseOptionRequest
                {
                    PlayerId = player.Id,
                    Prompt = $"开局手气卡：剩余 {remaining}/{_luckCardCount} 张，是否更换起始手牌？",
                    Options =
                    [
                        new DecisionOption("use_luck", $"使用手气卡（剩 {remaining} 张）"),
                        new DecisionOption("keep_hand", "保留当前手牌"),
                    ],
                    AllowCancel = true,
                };
                var decision = await _agents[player.Id].DecideAsync(request, cancellationToken);
                if (decision.Canceled || decision.OptionId == "keep_hand")
                {
                    break;
                }

                if (decision.OptionId != "use_luck")
                {
                    throw new InvalidDecisionException(player.Id, $"Invalid luck card option '{decision.OptionId}'.");
                }

                var handCount = player.Hand.Count;
                if (handCount == 0)
                {
                    break;
                }

                State.DrawPile.AddRange(player.Hand);
                player.Hand.Clear();
                State.Random.Shuffle(State.DrawPile);
                await ExecuteAsync(
                    TakeFromDrawPileAction.ToZone(
                        handCount,
                        CardZone.Hand,
                        destinationPlayerId: player.Id,
                        sourceId: player.Id,
                        reason: CardMoveReason.Draw,
                        throwIfExhausted: true),
                    cancellationToken);

                State.Log.Add($"Player {player.Id} uses a luck card ({remaining - 1} left) and redraws {handCount} cards.");
            }
        }
    }

    /// <summary>Draws cards for a player, refilling from the discard pile when necessary.</summary>
    public Task DrawCardsAsync(int playerId, int count, CancellationToken cancellationToken = default) =>
        ExecuteAsync(new DrawCardsAction(playerId, count), cancellationToken);

    /// <summary>Moves one card from a player's hand to the discard pile.</summary>
    public void DiscardFromHand(int playerId, int cardId)
    {
        var player = State.Player(playerId);
        if (!player.Hand.Remove(cardId))
        {
            throw new GameRuleException($"Card {cardId} is not in player {playerId}'s hand.");
        }

        State.DiscardPile.Add(cardId);
        TriggerSync(new GameEvent
        {
            Type = GameEventType.AfterCardsMoved,
            Source = player,
            CardIds = [cardId],
            Amount = 1,
            FromZone = CardZone.Hand,
            ToZone = CardZone.DiscardPile,
            MoveReason = CardMoveReason.Discard,
        });
    }

    private async Task RunPhaseAsync(PlayerState player, GamePhase phase, CancellationToken cancellationToken)
    {
        State.Phase = phase;
        State.Log.Add($"Player {player.Id}: {phase} phase.");

        switch (phase)
        {
            case GamePhase.Judgment:
                await RunJudgmentPhaseAsync(player, cancellationToken);
                break;
            case GamePhase.Draw:
                if (player.SkipDrawPhase)
                {
                    State.Log.Add($"Player {player.Id}: draw phase skipped.");
                    player.SkipDrawPhase = false;
                    break;
                }

                var drawPhaseEvent = new GameEvent
                {
                    Type = GameEventType.DrawPhase,
                    Target = player,
                    Amount = 2,
                };
                await TriggerAsync(drawPhaseEvent, cancellationToken);
                if (drawPhaseEvent.Cancel || !player.Alive || State.Winner != GameWinner.None)
                {
                    break;
                }

                await DrawCardsAsync(player.Id, Math.Max(0, drawPhaseEvent.Amount), cancellationToken);
                if (!player.Alive || State.Winner != GameWinner.None)
                {
                    break;
                }

                await TriggerAsync(
                    new GameEvent
                    {
                        Type = GameEventType.AfterDrawPhase,
                        Target = player,
                        Amount = Math.Max(0, drawPhaseEvent.Amount),
                    },
                    cancellationToken);

                break;
            case GamePhase.Discard:
                await RunDiscardAsync(player, cancellationToken);
                break;
            case GamePhase.Prepare:
                await TriggerAsync(
                    new GameEvent
                    {
                        Type = GameEventType.PreparePhaseStart,
                        Target = player,
                    },
                    cancellationToken);
                if (!player.Alive || State.Winner != GameWinner.None)
                {
                    break;
                }

                await TriggerAsync(
                    new GameEvent
                    {
                        Type = GameEventType.PreparePhase,
                        Target = player,
                    },
                    cancellationToken);
                break;
            case GamePhase.Finish:
                await TriggerAsync(
                    new GameEvent
                    {
                        Type = GameEventType.FinishPhase,
                        Target = player,
                    },
                    cancellationToken);
                break;
            case GamePhase.Play:
                if (player.SkipPlayPhase)
                {
                    State.Log.Add($"Player {player.Id}: play phase skipped.");
                    player.SkipPlayPhase = false;
                    break;
                }

                var playStartEvent = new GameEvent
                {
                    Type = GameEventType.PlayPhaseStart,
                    Target = player,
                };
                await TriggerAsync(playStartEvent, cancellationToken);
                if (playStartEvent.Cancel)
                {
                    break;
                }

                await RunPlayPhaseAsync(player, cancellationToken);
                break;
            default:
                throw new InvalidOperationException($"Unexpected phase {phase}.");
        }
    }

    private async Task RunDiscardAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (SkipsDiscardPhase(player))
        {
            return;
        }

        var handLimit = player.BuquCards.Count > 0
            ? Math.Max(1, player.BuquCards.Count)
            : player.Hp;
        foreach (var modifier in GetRuleModifiers(player))
        {
            handLimit += modifier.GetMaxHandCardsModifier(State, player);
        }

        var excess = player.Hand.Count - handLimit;
        if (excess <= 0)
        {
            return;
        }

        var discardStartEvent = new GameEvent
        {
            Type = GameEventType.DiscardPhaseStart,
            Target = player,
            Amount = excess,
        };
        await TriggerAsync(discardStartEvent, cancellationToken);
        if (discardStartEvent.Cancel)
        {
            return;
        }

        var request = new ChooseCardsRequest
        {
            PlayerId = player.Id,
            Prompt = $"弃牌阶段：请弃置 {excess} 张手牌",
            CandidateCardIds = player.Hand.ToArray(),
            MinCount = excess,
            MaxCount = excess,
            AllowCancel = false,
        };
        var selected = await AskChooseCardsAsync(request, cancellationToken);
        if (selected.Count > 0)
        {
            await ExecuteAsync(MoveCardsAction.DiscardFromHand(player.Id, selected), cancellationToken);
            await TriggerAsync(
                new GameEvent
                {
                    Type = GameEventType.DiscardPhaseFinished,
                    Target = player,
                    CardIds = selected,
                    Amount = selected.Count,
                },
                cancellationToken);
        }
    }

    internal async Task<IReadOnlyList<int>> AskChooseCardsAsync(ChooseCardsRequest request, CancellationToken cancellationToken)
    {
        var agent = _agents[request.PlayerId];
        var decision = await agent.DecideAsync(request, cancellationToken);

        if (decision.Canceled)
        {
            if (request.AllowCancel)
            {
                return Array.Empty<int>();
            }

            throw new InvalidDecisionException(request.PlayerId, "A canceled answer is not allowed for this request.");
        }

        var selected = decision.CardIds;
        if (selected.Count < request.MinCount || selected.Count > request.MaxCount)
        {
            throw new InvalidDecisionException(
                request.PlayerId,
                $"Expected {request.MinCount}..{request.MaxCount} cards, got {selected.Count}.");
        }

        var seen = new HashSet<int>();
        foreach (var cardId in selected)
        {
            if (!seen.Add(cardId))
            {
                throw new InvalidDecisionException(request.PlayerId, $"Card {cardId} was selected more than once.");
            }

            if (!request.CandidateCardIds.Contains(cardId))
            {
                throw new InvalidDecisionException(request.PlayerId, $"Card {cardId} is not a valid candidate.");
            }
        }

        return selected.ToArray();
    }

    private void AdvanceToNextAlive()
    {
        var currentId = State.CurrentPlayerId;
        var count = State.Players.Count;
        for (var offset = 1; offset <= count; offset++)
        {
            var candidateId = (currentId + offset) % count;
            if (State.Player(candidateId).Alive)
            {
                State.CurrentPlayerId = candidateId;
                return;
            }
        }
    }

    private void RefillDrawPile()
    {
        if (State.DiscardPile.Count == 0)
        {
            return;
        }

        State.DrawPile.AddRange(State.DiscardPile);
        State.DiscardPile.Clear();
        State.Random.Shuffle(State.DrawPile);
        State.Log.Add("Draw pile was empty; the discard pile was shuffled into a new draw pile.");
        TriggerSync(new GameEvent
        {
            Type = GameEventType.DrawPileRefilled,
            Amount = State.DrawPile.Count,
            IsSynchronous = true,
        });
    }

    private static void ValidateFixedIdentities(Identity[] identities, int playerCount)
    {
        if (identities.Length != playerCount)
        {
            throw new ArgumentException("FixedIdentities must have one entry per player.", nameof(GameSetup.FixedIdentities));
        }

        if (identities.Count(identity => identity == Identity.Lord) != 1)
        {
            throw new ArgumentException("FixedIdentities must contain exactly one Lord.", nameof(GameSetup.FixedIdentities));
        }
    }
}
