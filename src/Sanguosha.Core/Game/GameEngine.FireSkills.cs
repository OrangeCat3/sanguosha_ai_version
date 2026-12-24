using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    /// <summary>拼点：双方各选一张手牌比较点数，两张牌均置入弃牌堆。返回发起者是否赢。</summary>
    internal async Task<bool?> PindianAsync(
        PlayerState initiator,
        PlayerState target,
        CancellationToken cancellationToken)
    {
        if (initiator.Hand.Count == 0 || target.Hand.Count == 0)
        {
            return null;
        }

        var first = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = initiator.Id,
                Prompt = $"拼点：请选择一张手牌与 {target.Name} 拼点",
                CandidateCardIds = initiator.Hand.ToArray(),
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (first.Count != 1)
        {
            return null;
        }

        var second = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = target.Id,
                Prompt = $"拼点：{initiator.Name} 与你拼点，请选择一张手牌",
                CandidateCardIds = target.Hand.ToArray(),
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (second.Count != 1)
        {
            return null;
        }

        var firstId = first[0];
        var secondId = second[0];
        RemoveHandCard(initiator, firstId);
        State.DiscardPile.Add(firstId);
        RemoveHandCard(target, secondId);
        State.DiscardPile.Add(secondId);
        var firstRank = State.Card(firstId).Rank;
        var secondRank = State.Card(secondId).Rank;
        State.Log.Add(
            $"Pindian: player {initiator.Id} card {firstId} (rank {firstRank}) vs player {target.Id} card {secondId} (rank {secondRank}).");
        return firstRank > secondRank;
    }

    /// <summary>典韦·强袭：失去 1 点体力或弃置武器牌，对攻击范围内一名其他角色造成 1 点伤害。</summary>
    internal async Task ExecuteQiangxiAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.UsedSkillsThisTurn.Contains("强袭"))
        {
            throw new GameRuleException("强袭 may only be used once per play phase.");
        }

        var attackRange = DistanceCalculator.AttackRange(State, player.Id);
        var targets = State.AlivePlayers
            .Where(candidate =>
                candidate.Id != player.Id &&
                DistanceCalculator.Distance(State, player.Id, candidate.Id) <= attackRange)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        var targetChoice = await AskChoiceAsync(
            player,
            "强袭：选择攻击范围内的一名其他角色造成 1 点伤害",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var target = State.Player(int.Parse(targetChoice["target:".Length..]));
        string costChoice;
        if (player.Equipment.ContainsKey(EquipSlot.Weapon))
        {
            var choice = await AskChoiceAsync(
                player,
                "强袭：请选择发动代价",
                [
                    new DecisionOption("losehp", "失去 1 点体力"),
                    new DecisionOption("weapon", "弃置一张武器牌"),
                ],
                cancellationToken);
            if (choice is null)
            {
                return;
            }

            costChoice = choice;
        }
        else
        {
            costChoice = "losehp";
        }

        if (costChoice == "weapon")
        {
            if (!player.Equipment.Remove(EquipSlot.Weapon, out var weaponCardId))
            {
                return;
            }

            OnEquipmentLost(player, weaponCardId);
            State.DiscardPile.Add(weaponCardId);
        }
        else
        {
            await LoseHpAsync(player, 1, null, cancellationToken);
        }

        player.UsedSkillsThisTurn.Add("强袭");
        State.Log.Add($"Player {player.Id} uses [强袭] on player {target.Id} (cost: {costChoice}).");
        if (player.Alive && State.Winner == GameWinner.None && target.Alive)
        {
            await DealDamageAsync(player.Id, target.Id, 1, DamageNature.Normal, cancellationToken);
        }
    }

    /// <summary>荀彧·驱虎：与体力值大于自己的角色拼点；赢则令其伤害其攻击范围内一名角色，没赢则其伤害荀彧。</summary>
    internal async Task ExecuteQuhuAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.UsedSkillsThisTurn.Contains("驱虎"))
        {
            throw new GameRuleException("驱虎 may only be used once per play phase.");
        }

        var targets = State.AlivePlayers
            .Where(candidate =>
                candidate.Id != player.Id &&
                candidate.Hand.Count > 0 &&
                candidate.Hp > player.Hp)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (targets.Length == 0 || player.Hand.Count == 0)
        {
            return;
        }

        var targetChoice = await AskChoiceAsync(
            player,
            "驱虎：选择一名体力值大于你的角色进行拼点",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var target = State.Player(int.Parse(targetChoice["target:".Length..]));
        var won = await PindianAsync(player, target, cancellationToken);
        if (won is null)
        {
            return;
        }

        player.UsedSkillsThisTurn.Add("驱虎");
        if (won.Value)
        {
            var attackRange = DistanceCalculator.AttackRange(State, target.Id);
            var victims = State.AlivePlayers
                .Where(candidate =>
                    candidate.Id != target.Id &&
                    DistanceCalculator.Distance(State, target.Id, candidate.Id) <= attackRange)
                .OrderBy(candidate => candidate.Seat)
                .ToArray();
            if (victims.Length == 0)
            {
                return;
            }

            var victimChoice = await AskChoiceAsync(
                player,
                $"驱虎：你赢了拼点，选择 {target.Name} 攻击范围内的一名角色受到其造成的 1 点伤害",
                victims.Select(candidate => new DecisionOption(
                    $"target:{candidate.Id}",
                    $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
                cancellationToken);
            if (victimChoice is null)
            {
                return;
            }

            var victim = State.Player(int.Parse(victimChoice["target:".Length..]));
            State.Log.Add(
                $"Player {player.Id} uses [驱虎] and wins the pindian; player {target.Id} deals 1 damage to player {victim.Id}.");
            await DealDamageAsync(target.Id, victim.Id, 1, DamageNature.Normal, cancellationToken);
        }
        else
        {
            State.Log.Add(
                $"Player {player.Id} uses [驱虎] but does not win the pindian; player {target.Id} deals 1 damage to them.");
            await DealDamageAsync(target.Id, player.Id, 1, DamageNature.Normal, cancellationToken);
        }
    }

    /// <summary>太史慈·天义（简化）：拼点赢则本回合可额外使用一张杀且杀无距离限制；没赢则本回合不能使用杀。</summary>
    internal async Task ExecuteTianyiAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.UsedSkillsThisTurn.Contains("天义"))
        {
            throw new GameRuleException("天义 may only be used once per play phase.");
        }

        var targets = State.AlivePlayers
            .Where(candidate => candidate.Id != player.Id && candidate.Hand.Count > 0)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (targets.Length == 0 || player.Hand.Count == 0)
        {
            return;
        }

        var targetChoice = await AskChoiceAsync(
            player,
            "天义：选择一名角色进行拼点",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var target = State.Player(int.Parse(targetChoice["target:".Length..]));
        var won = await PindianAsync(player, target, cancellationToken);
        if (won is null)
        {
            return;
        }

        player.UsedSkillsThisTurn.Add("天义");
        player.Flags.Remove("天义胜");
        player.Flags.Remove("天义败");
        player.Flags.Add(won.Value ? "天义胜" : "天义败");
        State.Log.Add(
            $"Player {player.Id} uses [天义] against player {target.Id}: {(won.Value ? "won" : "did not win")} the pindian.");
    }

    /// <summary>庞统·涅槃（限定技）：濒死时弃置区域内所有牌，复原武将牌，摸三张牌，将体力回复至 3 点。</summary>
    internal async Task<bool> TryNiepanAsync(PlayerState dying, CancellationToken cancellationToken)
    {
        if (!dying.Alive ||
            !dying.Skills.Contains("涅槃") ||
            dying.Flags.Contains("涅槃已用") ||
            dying.Hp > 0)
        {
            return false;
        }

        var accepted = await AskYesNoAsync(
            dying,
            "涅槃：是否弃置区域内所有牌并复原武将牌，摸三张牌，将体力回复至 3 点？（限定技）",
            cancellationToken);
        if (!accepted)
        {
            return false;
        }

        dying.Flags.Add("涅槃已用");
        DiscardAllZones(dying);
        dying.Flags.Remove("翻面");
        dying.Flags.Remove("天义胜");
        dying.Flags.Remove("天义败");
        dying.Flags.Remove("裸衣");
        dying.IsChained = false;
        dying.Hp = Math.Min(3, dying.MaxHp);
        State.Log.Add($"Player {dying.Id} uses [涅槃] (limited), restores HP to {dying.Hp} and draws 3 cards.");
        await DrawCardsAsync(dying.Id, 3, cancellationToken);
        return true;
    }

    /// <summary>颜良文丑·双雄：摸牌阶段可改为判定并获得判定牌；本回合可将与判定牌颜色不同的手牌当【决斗】使用。</summary>
    internal async Task<bool> TryUseShuangxiongAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (!player.Skills.Contains("双雄"))
        {
            return false;
        }

        var accepted = await AskYesNoAsync(
            player,
            "双雄：是否放弃摸牌，改为判定并获得判定牌，本回合可将与其颜色不同的手牌当【决斗】使用？",
            cancellationToken);
        if (!accepted)
        {
            return false;
        }

        var judgment = await JudgeAsync(player, cancellationToken, "双雄");
        if (State.ProcessingArea.Remove(judgment.CardId))
        {
            player.Hand.Add(judgment.CardId);
        }

        player.Flags.Remove("双雄红");
        player.Flags.Remove("双雄黑");
        player.Flags.Add(judgment.Color == CardColor.Red ? "双雄红" : "双雄黑");
        State.Log.Add(
            $"Player {player.Id} uses [双雄], judges {judgment.Color} {judgment.Suit} {judgment.Rank} and obtains card {judgment.CardId}.");
        return true;
    }

    /// <summary>神周瑜·琴音：弃牌阶段弃置至少两张手牌后，可令所有角色各回复 1 点或各失去 1 点体力。</summary>
    internal async Task TryUseQinyinAsync(PlayerState player, int discardedCount, CancellationToken cancellationToken)
    {
        if (!player.Skills.Contains("琴音") || discardedCount < 2 || !player.Alive ||
            State.Winner != GameWinner.None)
        {
            return;
        }

        var choice = await AskChoiceAsync(
            player,
            "琴音：令所有角色各回复 1 点体力，或令所有角色各失去 1 点体力？",
            [
                new DecisionOption("heal", "所有角色各回复 1 点体力"),
                new DecisionOption("lose", "所有角色各失去 1 点体力"),
            ],
            cancellationToken);
        if (choice == "heal")
        {
            foreach (var target in State.AlivePlayers.ToArray())
            {
                HealPlayer(target, 1);
            }

            State.Log.Add($"Player {player.Id} uses [琴音] and all characters recover 1 HP.");
        }
        else if (choice == "lose")
        {
            foreach (var target in State.AlivePlayers.ToArray())
            {
                if (State.Winner != GameWinner.None)
                {
                    break;
                }

                await LoseHpAsync(target, 1, null, cancellationToken);
            }

            State.Log.Add($"Player {player.Id} uses [琴音] and all characters lose 1 HP.");
        }
    }
}
