using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    /// <summary>Deals damage, then runs dying/death/victory processing.</summary>
    public Task DealDamageAsync(
        int? sourceId,
        int targetId,
        int amount,
        DamageNature nature = DamageNature.Normal,
        CancellationToken cancellationToken = default,
        int? causingCardId = null,
        bool ignoreArmor = false) =>
        ExecuteAsync(
            new DealDamageAction(sourceId, targetId, amount, nature, causingCardId, ignoreArmor),
            cancellationToken);

    private async Task ResolveDealDamageCoreAsync(
        int? sourceId,
        PlayerState? source,
        PlayerState target,
        int amount,
        DamageNature nature,
        CancellationToken cancellationToken,
        int? causingCardId,
        bool ignoreArmor)
    {
        if (!target.Alive || amount <= 0)
        {
            return;
        }

        if (nature != DamageNature.Thunder &&
            State.Players.Any(candidate => candidate.Alive && candidate.DawuTargets.Contains(target.Id)))
        {
            State.Log.Add($"Player {target.Id} is protected by [大雾]; {nature} damage is prevented.");
            return;
        }

        if (nature == DamageNature.Fire &&
            State.Players.Any(candidate => candidate.Alive && candidate.KuangfengTargets.Contains(target.Id)))
        {
            amount += 1;
            State.Log.Add($"Player {target.Id} is marked by [狂风]; fire damage increases by 1.");
        }

        var damageArmorId = ignoreArmor ? null : GetArmorDefinitionId(target);
        if (damageArmorId is not null)
        {
            if (damageArmorId == "tengjia" && nature == DamageNature.Fire)
            {
                amount += 1;
            }
            else if (damageArmorId == "baiyin" && amount > 1)
            {
                amount = 1;
            }
        }

        var takingEvent = new GameEvent
        {
            Type = GameEventType.DamageTaking,
            Source = source,
            Target = target,
            CardId = causingCardId,
            Amount = amount,
            Nature = nature,
            IgnoreArmor = ignoreArmor,
        };
        await TriggerAsync(takingEvent, cancellationToken);
        if (takingEvent.Cancel || !target.Alive)
        {
            return;
        }

        int? distanceAtDamage = source is { Alive: true } && source.Id != target.Id
            ? DistanceCalculator.Distance(State, source.Id, target.Id)
            : null;
        var propagateElementalChain = nature != DamageNature.Normal && target.IsChained;
        target.Hp -= amount;

        await TriggerAsync(
            new GameEvent
            {
                Type = GameEventType.DamageInflicted,
                Source = source,
                Target = target,
                CardId = causingCardId,
                Amount = amount,
                Nature = nature,
            },
            cancellationToken);

        State.Log.Add(
            $"Player {sourceId?.ToString() ?? "none"} deals {amount} {nature} damage to player {target.Id}; HP now {target.Hp}.");

        if (target.Hp <= 0)
        {
            await ResolveDyingAsync(target, sourceId, cancellationToken);
        }

        if (source is { Alive: true })
        {
            await TriggerAsync(
                new GameEvent
                {
                    Type = GameEventType.DamageDealt,
                    Source = source,
                    Target = target,
                    CardId = causingCardId,
                    Amount = amount,
                    Nature = nature,
                    DistanceAtDamage = distanceAtDamage,
                },
                cancellationToken);
        }

        if (target.Alive)
        {
            await TriggerAsync(
                new GameEvent
                {
                    Type = GameEventType.Damaged,
                    Source = source,
                    Target = target,
                    CardId = causingCardId,
                    Amount = amount,
                    Nature = nature,
                },
                cancellationToken);
        }

        if (propagateElementalChain && State.Winner == GameWinner.None)
        {
            var chainedPlayers = AlivePlayersInActionOrderStartingFrom(target.Id)
                .Where(player => player.IsChained)
                .ToArray();
            foreach (var player in chainedPlayers)
            {
                player.IsChained = false;
            }

            foreach (var player in chainedPlayers)
            {
                if (player.Id == target.Id || !player.Alive)
                {
                    continue;
                }

                await DealDamageAsync(
                    sourceId,
                    player.Id,
                    amount,
                    nature,
                    cancellationToken,
                    causingCardId: causingCardId);
                if (State.Winner != GameWinner.None)
                {
                    break;
                }
            }
        }

        CheckVictory();
    }

    private async Task ResolveDyingAsync(PlayerState dying, int? killerId, CancellationToken cancellationToken)
    {
        await TriggerAsync(
            new GameEvent
            {
                Type = GameEventType.DyingStart,
                Target = dying,
            },
            cancellationToken);

        while (dying.Alive && dying.Hp <= 0)
        {
            var dyingEvent = new GameEvent
            {
                Type = GameEventType.Dying,
                Target = dying,
            };
            await TriggerAsync(dyingEvent, cancellationToken);
            if (!dying.Alive || dying.Hp > 0 || dyingEvent.Cancel)
            {
                continue;
            }

            var saved = false;
            var rescuers = AlivePlayersInActionOrderStartingFrom(State.CurrentPlayerId).ToArray();

            foreach (var rescuer in rescuers)
            {
                if (!dying.Alive || dying.Hp > 0)
                {
                    break;
                }

                if (IsDyingRescueProhibited(dying, rescuer))
                {
                    continue;
                }

                var peachCandidates = GetDyingSaveCandidates(dying, rescuer);
                if (peachCandidates.Length == 0)
                {
                    continue;
                }

                var request = new ChooseCardsRequest
                {
                    PlayerId = rescuer.Id,
                    Prompt = $"{dying.Name} 处于濒死状态（体力 {dying.Hp}），是否使用一张【桃】或【酒】？",
                    CandidateCardIds = peachCandidates,
                    MinCount = 1,
                    MaxCount = 1,
                    AllowCancel = true,
                };
                var selected = await AskChooseCardsAsync(request, cancellationToken);
                if (selected.Count == 0)
                {
                    continue;
                }

                var peachId = selected[0];
                RemoveHandCard(rescuer, peachId);
                State.DiscardPile.Add(peachId);
                var saveEvent = new GameEvent
                {
                    Type = GameEventType.DyingPeachUsed,
                    Source = rescuer,
                    Target = dying,
                    CardId = peachId,
                    Amount = 1,
                };
                await TriggerAsync(saveEvent, cancellationToken);
                dying.Hp += saveEvent.Amount;
                saved = true;
                State.Log.Add($"Player {rescuer.Id} uses [桃] to save player {dying.Id}; HP now {dying.Hp}.");
                break;
            }

            if (!saved)
            {
                await KillPlayerAsync(dying, killerId, cancellationToken);
                break;
            }
        }

        if (dying.Alive)
        {
            await TriggerAsync(
                new GameEvent
                {
                    Type = GameEventType.DyingFinished,
                    Target = dying,
                },
                cancellationToken);
        }
    }

    private Task KillPlayerAsync(PlayerState victim, int? killerId, CancellationToken cancellationToken) =>
        ExecuteAsync(new KillPlayerAction(victim.Id, killerId), cancellationToken);

    private async Task ResolveKillPlayerCoreAsync(PlayerState victim, int? killerId, CancellationToken cancellationToken)
    {
        if (!victim.Alive)
        {
            return;
        }

        victim.Alive = false;
        victim.IdentityRevealed = true;
        victim.IsChained = false;
        State.Log.Add($"Player {victim.Id} dies; identity {victim.Identity} revealed.");

        PlayerState? killer = killerId.HasValue ? State.Player(killerId.Value) : null;
        await TriggerAsync(
            new GameEvent
            {
                Type = GameEventType.Death,
                Target = victim,
                Source = killer,
            },
            cancellationToken);
        DiscardAllZones(victim);

        await TriggerAsync(
            new GameEvent
            {
                Type = GameEventType.AfterDeath,
                Target = victim,
                Source = killer,
            },
            cancellationToken);
        if (State.Winner != GameWinner.None)
        {
            return;
        }

        victim.MengyanMarks.Clear();

        if (killer is not null && killer.Alive && killer.Id != victim.Id)
        {
            if (victim.Identity == Identity.Rebel)
            {
                State.Log.Add($"Player {killer.Id} killed a rebel and draws 3 cards.");
                await DrawCardsAsync(killer.Id, 3, cancellationToken);
            }
            else if (victim.Identity == Identity.Loyalist && killer.IsLord)
            {
                State.Log.Add($"The lord killed a loyalist and discards all hand and equipment cards.");
                DiscardHandAndEquipment(killer);
            }
        }

        CheckVictory();
    }

    private void DiscardAllZones(PlayerState player)
    {
        State.DiscardPile.AddRange(player.Hand);
        ClearHandCards(player);

        foreach (var equipmentCardId in player.Equipment.Values.ToArray())
        {
            OnEquipmentLost(player, equipmentCardId);
        }

        State.DiscardPile.AddRange(player.Equipment.Values);
        player.Equipment.Clear();

        if (player.MuniuCards.Count > 0)
        {
            State.DiscardPile.AddRange(player.MuniuCards);
            player.MuniuCards.Clear();
        }

        State.DiscardPile.AddRange(player.JudgmentArea);
        player.JudgmentArea.Clear();

        if (player.StarCards.Count > 0)
        {
            State.DiscardPile.AddRange(player.StarCards);
            player.StarCards.Clear();
        }

        if (player.BuquCards.Count > 0)
        {
            State.DiscardPile.AddRange(player.BuquCards);
            player.BuquCards.Clear();
        }

        if (player.TianCards.Count > 0)
        {
            State.DiscardPile.AddRange(player.TianCards);
            player.TianCards.Clear();
        }

        player.RenMarks = 0;
        player.RageMarks = 0;
        player.KuangfengTargets.Clear();
        player.DawuTargets.Clear();
    }

    internal void DiscardHandAndEquipment(PlayerState player)
    {
        State.DiscardPile.AddRange(player.Hand);
        ClearHandCards(player);

        foreach (var equipmentCardId in player.Equipment.Values.ToArray())
        {
            OnEquipmentLost(player, equipmentCardId);
        }

        State.DiscardPile.AddRange(player.Equipment.Values);
        player.Equipment.Clear();

        if (player.MuniuCards.Count > 0)
        {
            State.DiscardPile.AddRange(player.MuniuCards);
            player.MuniuCards.Clear();
        }
    }

    /// <summary>Evaluates the classic identity victory conditions.</summary>
    public void CheckVictory()
    {
        if (State.Winner != GameWinner.None)
        {
            return;
        }

        var lord = State.Lord;
        if (!lord.Alive)
        {
            var alive = State.AlivePlayers.ToList();
            State.Winner = alive.Count == 1 && alive[0].Identity == Identity.Renegade
                ? GameWinner.Renegade
                : GameWinner.RebelSide;
            return;
        }

        var anyThreatAlive = State.AlivePlayers.Any(player =>
            player.Identity is Identity.Rebel or Identity.Renegade);
        if (!anyThreatAlive)
        {
            State.Winner = GameWinner.LordSide;
        }
    }
}
