using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    /// <summary>神诸葛亮·七星：开局发牌后或摸牌阶段结束时，可用任意张手牌与等量的“星”牌交换。</summary>
    internal async Task TryUseQixingSwapAsync(
        PlayerState player,
        CancellationToken cancellationToken,
        bool isOpening = false)
    {
        if (!player.Skills.Contains("七星") || player.StarCards.Count == 0 || player.Hand.Count == 0)
        {
            return;
        }

        var promptPrefix = isOpening ? "七星（开局）" : "七星";
        var accepted = await AskYesNoAsync(
            player,
            $"{promptPrefix}：是否用任意张手牌替换等量的『星』牌？",
            cancellationToken);
        if (!accepted)
        {
            return;
        }

        var maxSwap = Math.Min(player.Hand.Count, player.StarCards.Count);
        var handSelected = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = player.Id,
                Prompt = "七星：请选择要交给『星』的任意张手牌",
                CandidateCardIds = player.Hand.ToArray(),
                MinCount = 1,
                MaxCount = maxSwap,
                AllowCancel = true,
            },
            cancellationToken);
        if (handSelected.Count == 0)
        {
            return;
        }

        var starSelected = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = player.Id,
                Prompt = "七星：请选择等量的『星』牌换回手牌",
                CandidateCardIds = player.StarCards.ToArray(),
                MinCount = handSelected.Count,
                MaxCount = handSelected.Count,
                AllowCancel = true,
            },
            cancellationToken);
        if (starSelected.Count != handSelected.Count)
        {
            return;
        }

        foreach (var cardId in starSelected)
        {
            player.StarCards.Remove(cardId);
        }

        foreach (var cardId in handSelected)
        {
            RemoveHandCard(player, cardId);
            player.StarCards.Add(cardId);
        }

        player.Hand.AddRange(starSelected);
        State.Log.Add(
            $"Player {player.Id} uses [七星] and swaps {handSelected.Count} card(s) with [星].");
    }

    /// <summary>神诸葛亮·狂风：结束阶段弃置“星”，令一名角色直到其下回合开始受到的火焰伤害 +1。</summary>
    internal async Task TryUseKuangfengAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.StarCards.Count == 0)
        {
            return;
        }

        var accepted = await AskYesNoAsync(
            player,
            "狂风：是否弃置至少一张『星』牌，令一名角色直到你的下回合开始受到的火焰伤害 +1？",
            cancellationToken);
        if (!accepted)
        {
            return;
        }

        var stars = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = player.Id,
                Prompt = "狂风：请选择要弃置的『星』牌",
                CandidateCardIds = player.StarCards.ToArray(),
                MinCount = 1,
                MaxCount = player.StarCards.Count,
                AllowCancel = true,
            },
            cancellationToken);
        if (stars.Count == 0)
        {
            return;
        }

        var targets = State.AlivePlayers.OrderBy(candidate => candidate.Seat).ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        var targetChoice = await AskChoiceAsync(
            player,
            "狂风：选择直到你的下回合开始受到火焰伤害 +1 的角色",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                candidate.Name)).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var target = State.Player(int.Parse(targetChoice["target:".Length..]));
        foreach (var cardId in stars)
        {
            player.StarCards.Remove(cardId);
            State.DiscardPile.Add(cardId);
        }

        player.KuangfengTargets.Add(target.Id);
        State.Log.Add(
            $"Player {player.Id} uses [狂风], discards {stars.Count} star card(s), and marks player {target.Id}.");
    }

    /// <summary>神诸葛亮·大雾：结束阶段弃置“星”，令至多等量角色直到其下回合开始防止非雷电伤害。</summary>
    internal async Task TryUseDawuAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.StarCards.Count == 0)
        {
            return;
        }

        var accepted = await AskYesNoAsync(
            player,
            "大雾：是否弃置『星』牌，令至多等量角色直到你的下回合开始防止非雷电伤害？",
            cancellationToken);
        if (!accepted)
        {
            return;
        }

        var stars = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = player.Id,
                Prompt = "大雾：请选择要弃置的『星』牌",
                CandidateCardIds = player.StarCards.ToArray(),
                MinCount = 1,
                MaxCount = player.StarCards.Count,
                AllowCancel = true,
            },
            cancellationToken);
        if (stars.Count == 0)
        {
            return;
        }

        var chosen = new List<PlayerState>();
        for (var i = 0; i < stars.Count; i++)
        {
            var eligible = State.AlivePlayers
                .Where(candidate => chosen.All(existing => existing.Id != candidate.Id))
                .OrderBy(candidate => candidate.Seat)
                .ToArray();
            if (eligible.Length == 0)
            {
                break;
            }

            var choice = await AskChoiceAsync(
                player,
                $"大雾：选择第 {chosen.Count + 1} 名获得大雾保护的角色（取消则结束选择）",
                eligible
                    .Select(candidate => new DecisionOption($"target:{candidate.Id}", candidate.Name))
                    .Append(new DecisionOption("done", "结束选择"))
                    .ToArray(),
                cancellationToken);
            if (choice is null || choice == "done")
            {
                break;
            }

            chosen.Add(State.Player(int.Parse(choice["target:".Length..])));
        }

        if (chosen.Count == 0)
        {
            return;
        }

        foreach (var cardId in stars)
        {
            player.StarCards.Remove(cardId);
            State.DiscardPile.Add(cardId);
        }

        foreach (var target in chosen)
        {
            player.DawuTargets.Add(target.Id);
        }

        State.Log.Add(
            $"Player {player.Id} uses [大雾], discards {stars.Count} star card(s), and protects {chosen.Count} character(s).");
    }

    /// <summary>
    /// 神周瑜·业炎（完整 OL 规则）：限定技。
    /// 小业炎：选择至多三名角色，各造成 1 点火焰伤害；
    /// 大业炎：弃置四张不同花色手牌并失去 3 点体力，然后自由分配 2~3 点火焰伤害（单目标 3 点 / 2+1 分配 / 单目标 2 点）。
    /// </summary>
    internal async Task ExecuteYeyanAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.Flags.Contains("业炎已用"))
        {
            throw new GameRuleException("业炎 may only be used once per game.");
        }

        var aliveTargets = State.AlivePlayers.OrderBy(candidate => candidate.Seat).ToArray();
        if (aliveTargets.Length == 0)
        {
            return;
        }

        var modeOptions = new List<DecisionOption>
        {
            new("small", "小业炎：选择至多三名角色，各造成 1 点火焰伤害"),
        };
        if (player.Hand.Select(cardId => State.Card(cardId).Suit).Distinct().Count() >= 4 &&
            player.Hand.Count >= 4)
        {
            modeOptions.Add(new DecisionOption(
                "large",
                "大业炎：弃置四张不同花色手牌并失去 3 点体力，分配 2~3 点火焰伤害（支持 3 / 2+1 / 2）"));
        }

        var mode = await AskChoiceAsync(player, "业炎（限定技）：请选择发动方式", modeOptions.ToArray(), cancellationToken);
        if (mode is null)
        {
            return;
        }

        if (mode == "small")
        {
            var chosen = new List<PlayerState>();
            for (var i = 0; i < 3; i++)
            {
                var eligible = State.AlivePlayers
                    .Where(candidate => chosen.All(existing => existing.Id != candidate.Id))
                    .OrderBy(candidate => candidate.Seat)
                    .ToArray();
                if (eligible.Length == 0)
                {
                    break;
                }

                var choice = await AskChoiceAsync(
                    player,
                    $"业炎：选择第 {chosen.Count + 1} 名受到 1 点火焰伤害的角色（取消则结束选择）",
                    eligible
                        .Select(candidate => new DecisionOption($"target:{candidate.Id}", candidate.Name))
                        .Append(new DecisionOption("done", "结束选择"))
                        .ToArray(),
                    cancellationToken);
                if (choice is null || choice == "done")
                {
                    break;
                }

                chosen.Add(State.Player(int.Parse(choice["target:".Length..])));
            }

            if (chosen.Count == 0)
            {
                return;
            }

            player.Flags.Add("业炎已用");
            State.Log.Add(
                $"Player {player.Id} uses [业炎] (small) on {string.Join(", ", chosen.Select(target => target.Id))}.");
            foreach (var target in chosen)
            {
                if (!target.Alive)
                {
                    continue;
                }

                await ExecuteAsync(
                    new DealDamageAction(player.Id, target.Id, 1, DamageNature.Fire),
                    cancellationToken);
                if (State.Winner != GameWinner.None)
                {
                    break;
                }
            }
        }
        else
        {
            var splitOptions = new List<DecisionOption>
            {
                new("split:3", "单目标 3 点火焰伤害"),
            };
            if (aliveTargets.Length >= 2)
            {
                splitOptions.Add(new DecisionOption("split:2+1", "双目标分配：主目标 2 点 + 副目标 1 点火焰伤害"));
            }

            splitOptions.Add(new DecisionOption("split:2", "单目标 2 点火焰伤害"));

            var splitChoice = await AskChoiceAsync(
                player,
                "大业炎：请选择火焰伤害分配方式",
                splitOptions.ToArray(),
                cancellationToken);
            if (splitChoice is null)
            {
                return;
            }

            var primaryDamage = splitChoice == "split:3" ? 3 : 2;
            var primaryChoice = await AskChoiceAsync(
                player,
                $"大业炎：选择受到 {primaryDamage} 点火焰伤害的角色",
                aliveTargets.Select(candidate => new DecisionOption(
                    $"target:{candidate.Id}",
                    $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
                cancellationToken);
            if (primaryChoice is null)
            {
                return;
            }

            var primaryTarget = State.Player(int.Parse(primaryChoice["target:".Length..]));
            var assignments = new List<(PlayerState Target, int Damage)> { (primaryTarget, primaryDamage) };

            if (splitChoice == "split:2+1")
            {
                var secondaryCandidates = aliveTargets
                    .Where(candidate => candidate.Id != primaryTarget.Id)
                    .ToArray();
                var secondaryChoice = await AskChoiceAsync(
                    player,
                    "大业炎：选择受到 1 点火焰伤害的第二名角色",
                    secondaryCandidates.Select(candidate => new DecisionOption(
                        $"target:{candidate.Id}",
                        $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
                    cancellationToken);
                if (secondaryChoice is null)
                {
                    return;
                }

                var secondaryTarget = State.Player(int.Parse(secondaryChoice["target:".Length..]));
                assignments.Add((secondaryTarget, 1));
            }

            var costCards = new List<int>();
            foreach (var suit in new[] { Suit.Spade, Suit.Heart, Suit.Club, Suit.Diamond })
            {
                var cardId = player.Hand.FirstOrDefault(id => State.Card(id).Suit == suit);
                if (cardId != 0)
                {
                    costCards.Add(cardId);
                }
            }

            if (costCards.Count < 4)
            {
                return;
            }

            player.Flags.Add("业炎已用");
            await ExecuteAsync(MoveCardsAction.DiscardFromHand(player.Id, costCards), cancellationToken);
            var summary = string.Join(", ", assignments.Select(item => $"{item.Target.Id}({item.Damage})"));
            State.Log.Add(
                $"Player {player.Id} uses [业炎] (large, {splitChoice}) on {summary}, discarding {costCards.Count} suit-cost cards.");
            await ExecuteAsync(new LoseHpAction(player.Id, 3), cancellationToken);

            foreach (var (target, damage) in assignments)
            {
                if (State.Winner != GameWinner.None)
                {
                    break;
                }

                if (!target.Alive)
                {
                    continue;
                }

                await ExecuteAsync(
                    new DealDamageAction(player.Id, target.Id, damage, DamageNature.Fire),
                    cancellationToken);
            }
        }
    }
}
