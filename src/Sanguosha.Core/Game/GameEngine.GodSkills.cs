using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    /// <summary>
    /// 神吕蒙·涉猎（简化）：摸牌阶段可改为亮出牌堆顶五张，获得其中每种花色各一张，其余置入弃牌堆。
    /// 同花色多张时由玩家选择一张；取消选择则该花色不获得。
    /// </summary>
    internal async Task<bool> TryUseSheLieAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (!player.Skills.Contains("涉猎"))
        {
            return false;
        }

        if (State.DrawPile.Count == 0 && State.DiscardPile.Count == 0)
        {
            return false;
        }

        var accepted = await AskYesNoAsync(
            player,
            "涉猎：是否改为亮出牌堆顶五张牌，获得其中每种花色各一张，其余置入弃牌堆？",
            cancellationToken);
        if (!accepted)
        {
            return false;
        }

        var revealed = await ExecuteAsync(
            TakeFromDrawPileAction.RevealTop(5, sourceId: player.Id),
            cancellationToken);
        var remaining = revealed.ToList();
        var chosenCards = new List<int>();
        foreach (var suit in new[] { Suit.Spade, Suit.Heart, Suit.Club, Suit.Diamond })
        {
            var group = remaining
                .Where(cardId => State.Card(cardId).Suit == suit)
                .OrderBy(cardId => cardId)
                .ToArray();
            if (group.Length == 0)
            {
                continue;
            }

            int chosenCardId;
            if (group.Length == 1)
            {
                chosenCardId = group[0];
            }
            else
            {
                var options = group
                    .Select(cardId =>
                    {
                        var card = State.Card(cardId);
                        var definition = CardCatalog.Get(card.DefinitionId);
                        return new DecisionOption(
                            $"take:{cardId}",
                            $"{SuitLabel(card.Suit)} {RankLabel(card.Rank)} 【{definition.Name}】");
                    })
                    .ToArray();
                var choice = await AskChoiceAsync(
                    player,
                    $"涉猎：请选择一张{SuitLabel(suit)}牌获得",
                    options,
                    cancellationToken);
                if (choice is null)
                {
                    continue;
                }

                chosenCardId = int.Parse(choice["take:".Length..]);
            }

            if (remaining.Remove(chosenCardId))
            {
                chosenCards.Add(chosenCardId);
            }
        }

        player.Hand.AddRange(chosenCards);
        State.DiscardPile.AddRange(remaining);
        State.Log.Add(
            $"Player {player.Id} uses [涉猎], obtains {chosenCards.Count} card(s) and discards {remaining.Count} revealed card(s).");
        return true;
    }

    /// <summary>神吕蒙·攻心（简化）：观看一名其他角色的手牌；可展示其中一张红桃牌，弃置或置于牌堆顶。</summary>
    internal async Task ExecuteGongxinAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.UsedSkillsThisTurn.Contains("攻心"))
        {
            throw new GameRuleException("攻心 may only be used once per play phase.");
        }

        var targets = State.AlivePlayers
            .Where(candidate => candidate.Id != player.Id && candidate.Hand.Count > 0)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        var targetChoice = await AskChoiceAsync(
            player,
            "攻心：选择一名其他角色，观看其手牌",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（手牌 {candidate.Hand.Count} 张）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var target = State.Player(int.Parse(targetChoice["target:".Length..]));
        var heartCards = target.Hand
            .Where(cardId => State.Card(cardId).Suit == Suit.Heart)
            .ToArray();
        if (heartCards.Length == 0)
        {
            player.UsedSkillsThisTurn.Add("攻心");
            State.Log.Add($"Player {player.Id} uses [攻心] and views player {target.Id}'s hand (no heart cards).");
            return;
        }

        var heartOptions = heartCards
            .Select(cardId =>
            {
                var card = State.Card(cardId);
                var definition = CardCatalog.Get(card.DefinitionId);
                return new DecisionOption(
                    $"heart:{cardId}",
                    $"{SuitLabel(card.Suit)} {RankLabel(card.Rank)} 【{definition.Name}】");
            })
            .ToArray();
        var heartChoice = await AskChoiceAsync(
            player,
            $"攻心：{target.Name} 的手牌中有红桃牌，选择一张展示（可取消）",
            heartOptions,
            cancellationToken);
        if (heartChoice is null)
        {
            player.UsedSkillsThisTurn.Add("攻心");
            State.Log.Add($"Player {player.Id} uses [攻心] and views player {target.Id}'s hand.");
            return;
        }

        var cardId = int.Parse(heartChoice["heart:".Length..]);
        var definitionName = CardCatalog.Get(State.Card(cardId).DefinitionId).Name;
        var handling = await AskChoiceAsync(
            player,
            $"攻心：将展示的【{definitionName}】弃置，还是置于牌堆顶？",
            [
                new DecisionOption("discard", "弃置此牌"),
                new DecisionOption("top", "置于牌堆顶"),
            ],
            cancellationToken);
        if (!RemoveHandCard(target, cardId))
        {
            return;
        }

        player.UsedSkillsThisTurn.Add("攻心");
        if (handling == "top")
        {
            State.DrawPile.Insert(0, cardId);
            State.Log.Add(
                $"Player {player.Id} uses [攻心], reveals player {target.Id}'s heart card {cardId} and puts it on top of the draw pile.");
        }
        else
        {
            State.DiscardPile.Add(cardId);
            State.Log.Add(
                $"Player {player.Id} uses [攻心], reveals player {target.Id}'s heart card {cardId} and discards it.");
        }
    }
}
