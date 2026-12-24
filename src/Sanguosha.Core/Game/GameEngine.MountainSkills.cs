using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    /// <summary>刘禅·放权：弃置一张手牌结束出牌阶段，令一名其他角色获得一个额外回合。</summary>
    internal async Task ExecuteFangquanAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.UsedSkillsThisTurn.Contains("放权"))
        {
            throw new GameRuleException("放权 may only be used once per play phase.");
        }

        if (player.Hand.Count == 0)
        {
            return;
        }

        var targets = State.AlivePlayers
            .Where(candidate => candidate.Id != player.Id)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        var targetChoice = await AskChoiceAsync(
            player,
            "放权：选择获得额外回合的一名其他角色",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var target = State.Player(int.Parse(targetChoice["target:".Length..]));
        var selected = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = player.Id,
                Prompt = "放权：请弃置一张手牌",
                CandidateCardIds = player.Hand.ToArray(),
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count != 1)
        {
            return;
        }

        DiscardFromHand(player.Id, selected[0]);
        player.UsedSkillsThisTurn.Add("放权");
        player.Flags.Add("放权发动");
        State.PendingExtraTurnPlayerId = target.Id;
        State.Log.Add(
            $"Player {player.Id} uses [放权], discards card {selected[0]}, and grants an extra turn to player {target.Id}.");
    }

    /// <summary>姜维·挑衅：令攻击范围内含有姜维的一名其他角色选择对姜维出【杀】，或让姜维弃置其一张牌。</summary>
    internal async Task ExecuteTiaoxinAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.UsedSkillsThisTurn.Contains("挑衅"))
        {
            throw new GameRuleException("挑衅 may only be used once per play phase.");
        }

        var targets = State.AlivePlayers
            .Where(candidate =>
                candidate.Id != player.Id &&
                DistanceCalculator.Distance(State, candidate.Id, player.Id) <=
                DistanceCalculator.AttackRange(State, candidate.Id))
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        var targetChoice = await AskChoiceAsync(
            player,
            "挑衅：选择一名攻击范围内含有你的其他角色",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var target = State.Player(int.Parse(targetChoice["target:".Length..]));
        player.UsedSkillsThisTurn.Add("挑衅");
        State.Log.Add($"Player {player.Id} uses [挑衅] on player {target.Id}.");
        var slashCandidates = GetSlashResponseCandidates(target);
        string choice;
        if (slashCandidates.Length > 0)
        {
            var selected = await AskChoiceAsync(
                target,
                $"挑衅：{player.Name} 令你选择：对其使用一张【杀】，或令其弃置你的一张牌",
                [
                    new DecisionOption("slash", $"对 {player.Name} 使用一张【杀】"),
                    new DecisionOption("discard", "令其弃置你的一张牌"),
                ],
                cancellationToken);
            choice = selected ?? "discard";
        }
        else
        {
            choice = "discard";
        }

        if (choice == "slash")
        {
            var slashCardId = slashCandidates[0];
            RemoveHandCard(target, slashCardId);
            State.ProcessingArea.Add(slashCardId);
            State.Log.Add(
                $"Player {target.Id} answers [挑衅] with a 杀 (card {slashCardId}) on player {player.Id}.");
            await ResolveSlashAsync(
                target,
                player,
                CardCatalog.Get("sha"),
                slashCardId,
                1,
                cancellationToken);
            DiscardProcessingArea();
        }
        else if (HasAnyZoneCards(target))
        {
            var picked = await AskTargetCardAsync(player, target, cancellationToken);
            var cardId = TakeTargetCard(target, picked);
            State.DiscardPile.Add(cardId);
            State.Log.Add(
                $"Player {player.Id} discards card {cardId} from player {target.Id} via [挑衅].");
        }
    }

    /// <summary>张昭张纮·直谏：将一张装备牌置入其他角色空着的装备栏，然后摸一张牌。</summary>
    internal async Task ExecuteZhijianAsync(PlayerState player, CancellationToken cancellationToken)
    {
        var equipmentCards = player.Hand
            .Where(cardId => CardCatalog.Get(State.Card(cardId).DefinitionId).Category == CardCategory.Equipment)
            .ToArray();
        if (equipmentCards.Length == 0)
        {
            return;
        }

        var selected = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = player.Id,
                Prompt = "直谏：请选择一张装备牌置于其他角色的空装备栏",
                CandidateCardIds = equipmentCards,
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count != 1)
        {
            return;
        }

        var cardId = selected[0];
        var definition = CardCatalog.Get(State.Card(cardId).DefinitionId);
        if (definition.EquipSlot is not { } slot)
        {
            return;
        }

        var targets = State.AlivePlayers
            .Where(candidate => candidate.Id != player.Id && !candidate.Equipment.ContainsKey(slot))
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        var targetChoice = await AskChoiceAsync(
            player,
            $"直谏：将【{definition.Name}】置入一名其他角色的空装备栏",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var target = State.Player(int.Parse(targetChoice["target:".Length..]));
        if (target.Equipment.ContainsKey(slot))
        {
            return;
        }

        RemoveHandCard(player, cardId);
        target.Equipment[slot] = cardId;
        State.Log.Add(
            $"Player {player.Id} uses [直谏], puts [{definition.Name}] (card {cardId}) into player {target.Id}'s {slot} slot.");
        await DrawCardsAsync(player.Id, 1, cancellationToken);
    }

    /// <summary>蔡文姬·悲歌：角色受到【杀】伤害后，可弃一张手牌令其判定，按花色结算效果。</summary>
    internal async Task TryBeigeForOwnerAsync(
        PlayerState singer,
        PlayerState victim,
        PlayerState source,
        CancellationToken cancellationToken)
    {
        if (!singer.Alive || singer.Hand.Count == 0)
        {
            return;
        }

        var accepted = await AskYesNoAsync(
            singer,
            $"悲歌：{victim.Name} 受到【杀】的伤害，是否弃置一张手牌令其判定？",
            cancellationToken);
        if (!accepted)
        {
            return;
        }

        var selected = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = singer.Id,
                Prompt = "悲歌：请弃置一张手牌",
                CandidateCardIds = singer.Hand.ToArray(),
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count != 1)
        {
            return;
        }

        RemoveHandCard(singer, selected[0]);
        State.DiscardPile.Add(selected[0]);
        var judgment = await JudgeAsync(victim, cancellationToken, "悲歌");
        var effectiveSuit = GetEffectiveSuit(victim, judgment.Suit);
        State.Log.Add(
            $"Player {singer.Id} uses [悲歌] for player {victim.Id}: judgment {effectiveSuit} {judgment.Rank}.");
        DiscardJudgmentCardFromProcessing(victim, judgment.CardId);
        switch (effectiveSuit)
        {
            case Suit.Heart:
                if (victim.Alive && victim.Hp < victim.MaxHp)
                {
                    victim.Hp++;
                }

                break;
            case Suit.Diamond:
                if (victim.Alive)
                {
                    await DrawCardsAsync(victim.Id, 2, cancellationToken);
                }

                break;
            case Suit.Club:
                if (source.Alive && source.Hand.Count > 0)
                {
                    var count = Math.Min(2, source.Hand.Count);
                    var toDiscard = await AskChooseCardsAsync(
                        new ChooseCardsRequest
                        {
                            PlayerId = source.Id,
                            Prompt = "悲歌：请弃置手牌",
                            CandidateCardIds = source.Hand.ToArray(),
                            MinCount = count,
                            MaxCount = count,
                            AllowCancel = false,
                        },
                        cancellationToken);
                    foreach (var cardId in toDiscard)
                    {
                        DiscardFromHand(source.Id, cardId);
                    }
                }

                break;
            case Suit.Spade:
                if (source.Alive)
                {
                    source.Flags.Add("翻面");
                }

                break;
        }

        DiscardCardFromProcessing(judgment.CardId);
    }

    /// <summary>张昭张纮·固政：其他角色弃牌阶段结束时，可归还其中一张，自己获得其余。</summary>
    internal async Task TryUseGuzhengForOwnerAsync(
        PlayerState owner,
        PlayerState discarder,
        IReadOnlyList<int> discarded,
        CancellationToken cancellationToken)
    {
        var available = discarded.Where(cardId => State.DiscardPile.Contains(cardId)).ToArray();
        if (available.Length == 0 || owner.Id == discarder.Id || !owner.Alive)
        {
            return;
        }

        var accepted = await AskYesNoAsync(
            owner,
            $"固政：{discarder.Name} 在弃牌阶段弃置了 {available.Length} 张牌，是否将其中一张交还给他，然后获得其余的牌？",
            cancellationToken);
        if (!accepted)
        {
            return;
        }

        var returned = available[0];
        var obtained = 0;
        foreach (var cardId in available)
        {
            if (!State.DiscardPile.Remove(cardId))
            {
                continue;
            }

            if (cardId == returned)
            {
                discarder.Hand.Add(cardId);
            }
            else
            {
                owner.Hand.Add(cardId);
                obtained++;
            }
        }

        State.Log.Add(
            $"Player {owner.Id} uses [固政]: returns card {returned} to player {discarder.Id} and obtains {obtained} other card(s).");
    }
}
