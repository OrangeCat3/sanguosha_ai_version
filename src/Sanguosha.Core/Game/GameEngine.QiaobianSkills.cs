using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    /// <summary>张郃·巧变（摸牌分支）：弃一张手牌，跳过摸牌，改为随机获得至多两名其他角色各一张手牌。</summary>
    internal async Task<bool> TryUseQiaobianDrawAsync(PlayerState player, CancellationToken cancellationToken)
    {
        var accepted = await AskYesNoAsync(
            player,
            "巧变：是否弃置一张手牌并跳过摸牌阶段，改为获得至多两名角色各一张手牌？",
            cancellationToken);
        if (!accepted)
        {
            return false;
        }

        if (!await PayQiaobianCostAsync(player, cancellationToken))
        {
            return false;
        }

        State.Log.Add($"Player {player.Id} uses [巧变] to skip the draw phase.");
        var alreadyTaken = new HashSet<int>();
        for (var i = 0; i < 2; i++)
        {
            var eligible = State.AlivePlayers
                .Where(candidate =>
                    candidate.Id != player.Id &&
                    candidate.Hand.Count > 0 &&
                    !alreadyTaken.Contains(candidate.Id))
                .OrderBy(candidate => candidate.Seat)
                .ToArray();
            if (eligible.Length == 0)
            {
                break;
            }

            var choice = await AskChoiceAsync(
                player,
                "巧变：选择一名其他角色，随机获得其一张手牌（取消则结束选择）",
                eligible
                    .Select(candidate => new DecisionOption(
                        $"take:{candidate.Id}",
                        $"{candidate.Name}（手牌 {candidate.Hand.Count}）"))
                    .Append(new DecisionOption("done", "结束选择"))
                    .ToArray(),
                cancellationToken);
            if (choice is null || choice == "done")
            {
                break;
            }

            var target = State.Player(int.Parse(choice["take:".Length..]));
            if (target.Hand.Count == 0)
            {
                continue;
            }

            var index = State.Random.NextInt(target.Hand.Count);
            var removed = target.Hand[index];
            RemoveHandCardAt(target, index);
            player.Hand.Add(removed);
            alreadyTaken.Add(target.Id);
            State.Log.Add(
                $"Player {player.Id} uses [巧变] to take a hand card from player {target.Id}.");
        }

        return true;
    }

    /// <summary>张郃·巧变（出牌分支）：弃一张手牌，跳过出牌阶段，移动场上一张装备牌到另一名角色的空栏位。</summary>
    internal async Task<bool> TryUseQiaobianPlayAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (!State.AlivePlayers.Any(candidate => candidate.Equipment.Count > 0 || candidate.JudgmentArea.Count > 0))
        {
            return false;
        }

        var accepted = await AskYesNoAsync(
            player,
            "巧变：是否弃置一张手牌并跳过出牌阶段，移动场上的一张装备牌或判定牌？",
            cancellationToken);
        if (!accepted)
        {
            return false;
        }

        if (!await PayQiaobianCostAsync(player, cancellationToken))
        {
            return false;
        }

        State.Log.Add($"Player {player.Id} uses [巧变] to skip the play phase.");
        var owners = State.AlivePlayers
            .Where(candidate => candidate.Equipment.Count > 0 || candidate.JudgmentArea.Count > 0)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        var sourceChoice = await AskChoiceAsync(
            player,
            "巧变：选择一名角色，移动其装备区或判定区的一张牌",
            owners.Select(candidate => new DecisionOption(
                $"owner:{candidate.Id}",
                $"{candidate.Name}（装备 {candidate.Equipment.Count} / 判定 {candidate.JudgmentArea.Count}）")).ToArray(),
            cancellationToken);
        if (sourceChoice is null)
        {
            return true;
        }

        var source = State.Player(int.Parse(sourceChoice["owner:".Length..]));
        var movableOptions = new List<DecisionOption>();
        foreach (var slot in source.Equipment.Keys.OrderBy(slot => (int)slot))
        {
            var cardId = source.Equipment[slot];
            var definition = CardCatalog.Get(State.Card(cardId).DefinitionId);
            movableOptions.Add(new DecisionOption($"slot:{slot}", $"装备区【{definition.Name}】"));
        }

        for (var i = 0; i < source.JudgmentArea.Count; i++)
        {
            var cardId = source.JudgmentArea[i];
            var definition = CardCatalog.Get(State.Card(cardId).DefinitionId);
            movableOptions.Add(new DecisionOption($"judge:{i}", $"判定区【{definition.Name}】"));
        }

        if (movableOptions.Count == 0)
        {
            return true;
        }

        var cardChoice = await AskChoiceAsync(
            player,
            "巧变：选择要移动的牌",
            movableOptions,
            cancellationToken);
        if (cardChoice is null)
        {
            return true;
        }

        if (cardChoice.StartsWith("judge:", StringComparison.Ordinal))
        {
            var judgeIndex = int.Parse(cardChoice["judge:".Length..]);
            if (judgeIndex < 0 || judgeIndex >= source.JudgmentArea.Count)
            {
                return true;
            }

            var judgeCardId = source.JudgmentArea[judgeIndex];
            var judgeDef = CardCatalog.Get(State.Card(judgeCardId).DefinitionId);
            var judgeDests = State.AlivePlayers
                .Where(candidate => candidate.Id != source.Id && !HasDelayedTrick(candidate, judgeDef.Id))
                .OrderBy(candidate => candidate.Seat)
                .ToArray();
            if (judgeDests.Length == 0)
            {
                return true;
            }

            var destChoice = await AskChoiceAsync(
                player,
                $"巧变：将判定区【{judgeDef.Name}】移动到哪名角色的判定区？",
                judgeDests.Select(candidate => new DecisionOption($"dest:{candidate.Id}", candidate.Name)).ToArray(),
                cancellationToken);
            if (destChoice is null)
            {
                return true;
            }

            var destination = State.Player(int.Parse(destChoice["dest:".Length..]));
            if (HasDelayedTrick(destination, judgeDef.Id) || !source.JudgmentArea.Remove(judgeCardId))
            {
                return true;
            }

            destination.JudgmentArea.Add(judgeCardId);
            State.Log.Add(
                $"Player {player.Id} moves judgment card {judgeCardId} from player {source.Id} to player {destination.Id} via [巧变].");
            return true;
        }

        var equipSlot = Enum.Parse<EquipSlot>(cardChoice["slot:".Length..]);
        var destinations = State.AlivePlayers
            .Where(candidate => candidate.Id != source.Id && !candidate.Equipment.ContainsKey(equipSlot))
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (destinations.Length == 0)
        {
            return true;
        }

        var equipDestChoice = await AskChoiceAsync(
            player,
            "巧变：将装备移动到哪名角色的空装备栏？",
            destinations.Select(candidate => new DecisionOption(
                $"dest:{candidate.Id}",
                candidate.Name)).ToArray(),
            cancellationToken);
        if (equipDestChoice is null)
        {
            return true;
        }

        var equipDestination = State.Player(int.Parse(equipDestChoice["dest:".Length..]));
        if (equipDestination.Equipment.ContainsKey(equipSlot) ||
            !source.Equipment.Remove(equipSlot, out var movedCardId))
        {
            return true;
        }

        if (State.Card(movedCardId).DefinitionId == "muniu")
        {
            var carried = source.MuniuCards.ToArray();
            source.MuniuCards.Clear();
            equipDestination.MuniuCards.AddRange(carried);
            OnEquipmentLost(source, movedCardId, preserveMuniuCards: true);
        }
        else
        {
            OnEquipmentLost(source, movedCardId);
        }

        equipDestination.Equipment[equipSlot] = movedCardId;
        State.Log.Add(
            $"Player {player.Id} moves equipment card {movedCardId} from player {source.Id} to player {equipDestination.Id} via [巧变].");
        return true;
    }

    /// <summary>张郃·巧变（弃牌分支）：弃一张手牌，跳过弃牌阶段，将手牌摸至体力上限（至多 5 张）。</summary>
    internal async Task<bool> TryUseQiaobianDiscardAsync(PlayerState player, CancellationToken cancellationToken)
    {
        var accepted = await AskYesNoAsync(
            player,
            "巧变：是否弃置一张手牌并跳过弃牌阶段，将手牌摸至体力上限（至多摸五张）？",
            cancellationToken);
        if (!accepted)
        {
            return false;
        }

        if (!await PayQiaobianCostAsync(player, cancellationToken))
        {
            return false;
        }

        var drawCount = Math.Min(5, Math.Max(0, player.MaxHp - player.Hand.Count));
        if (drawCount > 0)
        {
            await DrawCardsAsync(player.Id, drawCount, cancellationToken);
        }

        State.Log.Add($"Player {player.Id} uses [巧变] to skip the discard phase and draws {drawCount} card(s).");
        return true;
    }

    private async Task<bool> PayQiaobianCostAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.Hand.Count == 0)
        {
            return false;
        }

        var selected = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = player.Id,
                Prompt = "巧变：请弃置一张手牌作为代价",
                CandidateCardIds = player.Hand.ToArray(),
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count != 1)
        {
            return false;
        }

        DiscardFromHand(player.Id, selected[0]);
        return true;
    }
}
