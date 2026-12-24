using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    /// <summary>
    /// 周泰·不屈（简化）：濒死时亮出牌堆顶一张牌作为“不屈”牌；若点数与已有均不同，
    /// 将该牌置于武将牌上并回复至 1 点体力，否则将此牌置入弃牌堆并继续正常濒死求桃。
    /// </summary>
    internal async Task<bool> TryBuquAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (!player.Alive || !player.Skills.Contains("不屈") || player.Hp > 0)
        {
            return false;
        }

        var taken = await ExecuteAsync(
            TakeFromDrawPileAction.RevealTop(1, sourceId: player.Id),
            cancellationToken);
        if (taken.Count == 0)
        {
            return false;
        }

        var cardId = taken[0];
        var card = State.Card(cardId);
        var duplicateRank = player.BuquCards.Any(existingId =>
            State.Card(existingId).Rank == card.Rank);
        if (!duplicateRank)
        {
            player.BuquCards.Add(cardId);
            player.Hp = 1;
            State.Log.Add(
                $"Player {player.Id} uses [不屈]: card {cardId} (rank {card.Rank}) is placed on the general card; HP becomes 1.");
            return true;
        }

        State.DiscardPile.Add(cardId);
        State.Log.Add(
            $"Player {player.Id}'s [不屈] reveals duplicate rank {card.Rank}; card {cardId} is discarded.");
        return false;
    }

    /// <summary>神关羽·武魂：死亡时，令拥有最多“梦魇”标记的一名其他存活角色（并列时由死者选择）判定；非【桃】/【桃园结义】则死亡。</summary>
    internal async Task ExecuteWuhunDeathAsync(PlayerState owner, CancellationToken cancellationToken)
    {
        if (owner.MengyanMarks.Count == 0)
        {
            return;
        }

        var aliveMarked = owner.MengyanMarks
            .Where(pair => pair.Key != owner.Id && pair.Value > 0 && State.Player(pair.Key).Alive)
            .ToArray();
        if (aliveMarked.Length == 0)
        {
            return;
        }

        var maxMarks = aliveMarked.Max(pair => pair.Value);
        var tiedTargets = aliveMarked
            .Where(pair => pair.Value == maxMarks)
            .Select(pair => State.Player(pair.Key))
            .OrderBy(candidate => candidate.Seat)
            .ToArray();

        PlayerState target;
        if (tiedTargets.Length == 1)
        {
            target = tiedTargets[0];
        }
        else
        {
            var choice = await AskChoiceAsync(
                owner,
                $"武魂：多名角色并列拥有 {maxMarks} 枚『梦魇』标记，请选择一名角色进行判定",
                tiedTargets.Select(candidate => new DecisionOption(
                    $"target:{candidate.Id}",
                    $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}，梦魇 {maxMarks}）")).ToArray(),
                cancellationToken,
                allowCancel: false);
            target = choice is not null && choice.StartsWith("target:", StringComparison.Ordinal)
                ? State.Player(int.Parse(choice["target:".Length..]))
                : tiedTargets[0];
        }

        var judgment = await JudgeAsync(target, cancellationToken, "武魂");
        var judgedDefinition = State.Card(judgment.CardId).DefinitionId;
        State.Log.Add(
            $"Player {owner.Id}'s [武魂] makes player {target.Id} judge: {judgedDefinition}, {judgment.Suit} {judgment.Rank}.");
        DiscardJudgmentCardFromProcessing(target, judgment.CardId);
        if (judgedDefinition is not ("tao" or "taoyuan"))
        {
            await KillPlayerAsync(target, null, cancellationToken);
        }
    }

    /// <summary>小乔·天香：受到伤害时，可弃置一张红桃手牌，将伤害转移给一名其他角色并令其摸已损失体力值的牌。</summary>
    internal async Task<bool> TryTianxiangAsync(
        PlayerState target,
        PlayerState? source,
        int amount,
        DamageNature nature,
        int? causingCardId,
        CancellationToken cancellationToken)
    {
        var heartCandidates = target.Hand
            .Where(cardId => GetEffectiveSuit(target, State.Card(cardId).Suit) == Suit.Heart)
            .ToArray();
        if (heartCandidates.Length == 0)
        {
            return false;
        }

        var otherPlayers = State.AlivePlayers
            .Where(candidate => candidate.Id != target.Id)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (otherPlayers.Length == 0)
        {
            return false;
        }

        var useTianxiang = await AskYesNoAsync(
            target,
            "天香：是否弃置一张红桃手牌，将此伤害转移给一名其他角色？",
            cancellationToken);
        if (!useTianxiang)
        {
            return false;
        }

        var selected = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = target.Id,
                Prompt = "天香：请选择一张红桃手牌弃置",
                CandidateCardIds = heartCandidates,
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count != 1)
        {
            return false;
        }

        var targetChoice = await AskChoiceAsync(
            target,
            "天香：选择转移伤害的目标",
            otherPlayers.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return false;
        }

        var newTarget = State.Player(int.Parse(targetChoice["target:".Length..]));
        var cardId = selected[0];
        RemoveHandCard(target, cardId);
        State.DiscardPile.Add(cardId);
        State.Log.Add(
            $"Player {target.Id} uses [天香], discards card {cardId}, and transfers {amount} {nature} damage to player {newTarget.Id}.");
        await DealDamageAsync(
            source?.Id,
            newTarget.Id,
            amount,
            nature,
            cancellationToken,
            causingCardId);
        if (newTarget.Alive)
        {
            var lostHp = Math.Max(0, newTarget.MaxHp - newTarget.Hp);
            if (lostHp > 0)
            {
                await DrawCardsAsync(newTarget.Id, lostHp, cancellationToken);
            }
        }

        return true;
    }

    /// <summary>张角·雷击：使用或打出【闪】后，可令一名角色判定，黑桃则造成 2 点雷电伤害。</summary>
    internal async Task TryLeijiAsync(PlayerState zhangjiao, CancellationToken cancellationToken)
    {
        if (!zhangjiao.Alive || !zhangjiao.Skills.Contains("雷击"))
        {
            return;
        }

        var targets = State.AlivePlayers.OrderBy(candidate => candidate.Seat).ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        var choice = await AskChoiceAsync(
            zhangjiao,
            "雷击：是否令一名角色进行判定？若为黑桃，你对其造成 2 点雷电伤害。",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (choice is null)
        {
            return;
        }

        var target = State.Player(int.Parse(choice["target:".Length..]));
        var judgment = await JudgeAsync(target, cancellationToken, "雷击");
        var effectiveSuit = GetEffectiveSuit(target, judgment.Suit);
        State.Log.Add(
            $"Player {zhangjiao.Id} uses [雷击]: player {target.Id} judges {effectiveSuit} {judgment.Rank}.");
        // 伤害结算前先将雷击判定牌置入弃牌堆，避免期间触发嵌套判定（如刚烈/不屈）时相互干扰。
        DiscardJudgmentCardFromProcessing(target, judgment.CardId);
        if (effectiveSuit == Suit.Spade)
        {
            await DealDamageAsync(
                zhangjiao.Id,
                target.Id,
                2,
                DamageNature.Thunder,
                cancellationToken);
        }
    }

    /// <summary>
    /// 夏侯渊·神速（简化版）：出牌阶段限一次，弃置一张装备牌，视为对一名其他角色使用【杀】。
    /// 未实现官方版本的“跳过判定+摸牌”或“跳过出牌阶段”分支。
    /// </summary>
    internal async Task ExecuteShensuAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.UsedSkillsThisTurn.Contains("神速"))
        {
            throw new GameRuleException("神速 may only be used once per play phase (simplified).");
        }

        var targets = State.AlivePlayers
            .Where(candidate => candidate.Id != player.Id && !IsKongchengProtected(candidate))
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (targets.Length == 0 || player.Equipment.Count == 0)
        {
            return;
        }

        var targetChoice = await AskChoiceAsync(
            player,
            "神速：选择【杀】的目标",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var target = State.Player(int.Parse(targetChoice["target:".Length..]));
        var costCandidates = player.Equipment.Values.ToArray();
        var selected = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = player.Id,
                Prompt = "神速：请弃置一张装备牌作为代价",
                CandidateCardIds = costCandidates,
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count != 1)
        {
            return;
        }

        var costCardId = selected[0];
        var slot = player.Equipment.FirstOrDefault(pair => pair.Value == costCardId).Key;
        if (!player.Equipment.Remove(slot))
        {
            return;
        }

        OnEquipmentLost(player, costCardId);
        State.DiscardPile.Add(costCardId);
        player.UsedSkillsThisTurn.Add("神速");
        var damageAmount = 1 + player.SlashDamageBonus + (player.Flags.Contains("裸衣") ? 1 : 0);
        player.SlashDamageBonus = 0;
        State.Log.Add(
            $"Player {player.Id} uses [神速] (simplified), discards equipment {costCardId}, and treats it as a 杀 on player {target.Id}.");
        await ResolveSlashAsync(
            player,
            target,
            CardCatalog.Get("sha"),
            costCardId,
            damageAmount,
            cancellationToken);
        DiscardProcessingArea();
    }
}
