using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    /// <summary>贾诩·乱武（简化）：限定技，其他角色依次选择对最近角色使用【杀】或失去 1 点体力。</summary>
    internal async Task ExecuteLuanwuAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.Flags.Contains("乱武已用"))
        {
            throw new GameRuleException("乱武 may only be used once per game.");
        }

        player.Flags.Add("乱武已用");
        State.Log.Add($"Player {player.Id} uses [乱武] (limited).");
        var others = AlivePlayersInActionOrderStartingFrom(State.CurrentPlayerId)
            .Where(candidate => candidate.Id != player.Id)
            .ToArray();
        foreach (var other in others)
        {
            if (!other.Alive || State.Winner != GameWinner.None)
            {
                break;
            }

            var nearestDistance = State.AlivePlayers
                .Where(candidate => candidate.Id != other.Id)
                .Min(candidate => DistanceCalculator.Distance(State, other.Id, candidate.Id));
            var nearest = State.AlivePlayers
                .Where(candidate =>
                    candidate.Id != other.Id &&
                    DistanceCalculator.Distance(State, other.Id, candidate.Id) == nearestDistance)
                .OrderBy(candidate => candidate.Seat)
                .ToArray();
            var slashCandidates = GetSlashResponseCandidates(other);
            string choice;
            if (slashCandidates.Length > 0 && nearest.Length > 0)
            {
                var selected = await AskChoiceAsync(
                    other,
                    "乱武：请选择：对与其距离最近的角色使用一张【杀】，或失去 1 点体力",
                    [
                        new DecisionOption("slash", "对距离最近的角色使用一张【杀】"),
                        new DecisionOption("losehp", "失去 1 点体力"),
                    ],
                    cancellationToken);
                choice = selected ?? "losehp";
            }
            else
            {
                choice = "losehp";
            }

            if (choice == "slash")
            {
                var slashCardId = slashCandidates[0];
                var target = nearest[0];
                RemoveHandCard(other, slashCardId);
                State.ProcessingArea.Add(slashCardId);
                State.Log.Add(
                    $"Player {other.Id} answers [乱武] with a 杀 from card {slashCardId} on player {target.Id}.");
                await ResolveSlashAsync(
                    other,
                    target,
                    CardCatalog.Get("sha"),
                    slashCardId,
                    1,
                    cancellationToken);
                DiscardProcessingArea();
            }
            else
            {
                State.Log.Add($"Player {other.Id} loses 1 HP to [乱武].");
                await LoseHpAsync(other, 1, null, cancellationToken);
            }
        }
    }

    /// <summary>神吕布·神愤：出牌阶段限一次，弃 6 枚暴怒标记，对所有其他角色各造成 1 点伤害，然后这些角色依次弃置装备区所有牌与 4 张手牌，最后你翻面。</summary>
    internal async Task ExecuteShenfenAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.UsedSkillsThisTurn.Contains("神愤"))
        {
            throw new GameRuleException("神愤 may only be used once per play phase.");
        }

        if (player.RageMarks < 6)
        {
            return;
        }

        player.RageMarks -= 6;
        player.UsedSkillsThisTurn.Add("神愤");
        State.Log.Add($"Player {player.Id} uses [神愤], spending 6 rage marks.");
        var targets = AlivePlayersInActionOrderStartingFrom(player.Id)
            .Where(candidate => candidate.Id != player.Id)
            .ToArray();

        foreach (var target in targets)
        {
            if (!target.Alive || State.Winner != GameWinner.None)
            {
                continue;
            }

            await DealDamageAsync(player.Id, target.Id, 1, DamageNature.Normal, cancellationToken);
        }

        foreach (var target in targets)
        {
            if (!target.Alive || State.Winner != GameWinner.None)
            {
                continue;
            }

            var lostEquipCount = 0;
            foreach (var slot in target.Equipment.Keys.ToArray())
            {
                if (target.Equipment.Remove(slot, out var equipmentCardId))
                {
                    OnEquipmentLost(target, equipmentCardId);
                    State.DiscardPile.Add(equipmentCardId);
                    lostEquipCount++;
                }
            }

            var discardCount = Math.Min(4, target.Hand.Count);
            if (discardCount > 0)
            {
                IReadOnlyList<int> handToDiscard;
                if (target.Hand.Count > 4)
                {
                    handToDiscard = await AskChooseCardsAsync(
                        new ChooseCardsRequest
                        {
                            PlayerId = target.Id,
                            Prompt = "神愤：请弃置 4 张手牌",
                            CandidateCardIds = target.Hand.ToArray(),
                            MinCount = 4,
                            MaxCount = 4,
                            AllowCancel = false,
                        },
                        cancellationToken);
                }
                else
                {
                    handToDiscard = target.Hand.ToArray();
                }

                foreach (var cardId in handToDiscard)
                {
                    if (RemoveHandCard(target, cardId))
                    {
                        State.DiscardPile.Add(cardId);
                    }
                }
            }

            State.Log.Add(
                $"Player {target.Id} discards {lostEquipCount} equipment card(s) and {discardCount} hand card(s) to [神愤].");
        }

        if (player.Alive && State.Winner == GameWinner.None)
        {
            player.Flags.Add("翻面");
            State.Log.Add($"Player {player.Id} flips face down after [神愤].");
        }
    }
}
