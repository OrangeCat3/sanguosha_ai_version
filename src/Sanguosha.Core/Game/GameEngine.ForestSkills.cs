using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    /// <summary>孟获·再起（简化）：摸牌阶段若已受伤，可亮出牌堆顶 X 张牌，红桃各回复 1 点体力，然后全部置入弃牌堆。</summary>
    internal async Task<bool> TryUseZaiqiAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (!player.Skills.Contains("再起") || player.Hp >= player.MaxHp)
        {
            return false;
        }

        var accepted = await AskYesNoAsync(
            player,
            "再起：是否改为亮出牌堆顶 X 张牌（X 为已损失体力），其中每张红桃回复 1 点体力，之后全部置入弃牌堆？",
            cancellationToken);
        if (!accepted)
        {
            return false;
        }

        var lostHp = player.MaxHp - player.Hp;
        var revealed = await ExecuteAsync(
            TakeFromDrawPileAction.RevealTop(lostHp, sourceId: player.Id),
            cancellationToken);
        var heartCount = 0;
        foreach (var cardId in revealed)
        {
            if (State.Card(cardId).Suit == Suit.Heart)
            {
                heartCount++;
                if (player.Hp < player.MaxHp)
                {
                    player.Hp++;
                }
            }
        }

        State.DiscardPile.AddRange(revealed);
        State.Log.Add(
            $"Player {player.Id} uses [再起], reveals {revealed.Count} card(s) and recovers {heartCount} HP.");
        return true;
    }

    /// <summary>孙坚·英魂（简化）：准备阶段若已受伤，可选一名其他角色并选择两种摸弃方案之一。</summary>
    internal async Task TryUseYinghunAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (!player.Skills.Contains("英魂") || player.Hp >= player.MaxHp)
        {
            return;
        }

        var lostHp = player.MaxHp - player.Hp;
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
            $"英魂：选择一名其他角色（你已损失 {lostHp} 点体力；取消则不发动）",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（手牌 {candidate.Hand.Count}）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var target = State.Player(int.Parse(targetChoice["target:".Length..]));
        var mode = await AskChoiceAsync(
            player,
            "英魂：请选择效果",
            [
                new DecisionOption("drawdiscard", $"令 {target.Name} 摸 {lostHp} 张牌，然后弃置其 {lostHp} 张牌"),
                new DecisionOption("drawone", $"令 {target.Name} 摸 1 张牌，然后弃置你的一张牌"),
            ],
            cancellationToken);
        if (mode == "drawdiscard")
        {
            await DrawCardsAsync(target.Id, lostHp, cancellationToken);
            var discardCount = Math.Min(lostHp, target.Hand.Count);
            if (discardCount > 0)
            {
                var selected = await AskChooseCardsAsync(
                    new ChooseCardsRequest
                    {
                        PlayerId = target.Id,
                        Prompt = $"英魂：请弃置 {discardCount} 张手牌",
                        CandidateCardIds = target.Hand.ToArray(),
                        MinCount = discardCount,
                        MaxCount = discardCount,
                        AllowCancel = false,
                    },
                    cancellationToken);
                foreach (var cardId in selected)
                {
                    DiscardFromHand(target.Id, cardId);
                }
            }

            State.Log.Add($"Player {player.Id} uses [英魂] on player {target.Id} (drawdiscard, X={lostHp}).");
        }
        else if (mode == "drawone")
        {
            await DrawCardsAsync(target.Id, 1, cancellationToken);
            if (HasAnyZoneCards(player))
            {
                var cardChoice = await AskTargetCardAsync(target, player, cancellationToken);
                var cardId = TakeTargetCard(player, cardChoice);
                State.DiscardPile.Add(cardId);
                State.Log.Add(
                    $"Player {player.Id} uses [英魂] on player {target.Id} (drawone); player {target.Id} discards card {cardId} from them.");
            }
        }
    }

    /// <summary>鲁肃·好施（简化）：额外摸两张后，若手牌大于 5，将一半（向下取整）交给手牌最少的一名其他角色。</summary>
    internal async Task ResolveHaoshiGiftAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (!player.Skills.Contains("好施") || player.Hand.Count <= 5)
        {
            return;
        }

        var giftCount = player.Hand.Count / 2;
        var targets = State.AlivePlayers
            .Where(candidate => candidate.Id != player.Id)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        var minHandCount = targets.Min(candidate => candidate.Hand.Count);
        var target = targets.First(candidate => candidate.Hand.Count == minHandCount);
        var selected = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = player.Id,
                Prompt = $"好施：请选择 {giftCount} 张手牌交给手牌最少的 {target.Name}",
                CandidateCardIds = player.Hand.ToArray(),
                MinCount = giftCount,
                MaxCount = giftCount,
                AllowCancel = false,
            },
            cancellationToken);
        foreach (var cardId in selected)
        {
            if (RemoveHandCard(player, cardId))
            {
                target.Hand.Add(cardId);
            }
        }

        State.Log.Add(
            $"Player {player.Id} uses [好施] and gives {selected.Count} card(s) to player {target.Id}.");
    }

    /// <summary>鲁肃·缔盟：出牌阶段限一次，选择两名其他角色，弃置其手牌数之差张牌，然后交换其手牌。</summary>
    internal async Task ExecuteDimengAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.UsedSkillsThisTurn.Contains("缔盟"))
        {
            throw new GameRuleException("缔盟 may only be used once per play phase.");
        }

        var others = State.AlivePlayers
            .Where(candidate => candidate.Id != player.Id)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (others.Length < 2)
        {
            return;
        }

        var firstChoice = await AskChoiceAsync(
            player,
            "缔盟：选择第一名交换手牌的角色",
            others.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（手牌 {candidate.Hand.Count}）")).ToArray(),
            cancellationToken);
        if (firstChoice is null)
        {
            return;
        }

        var first = State.Player(int.Parse(firstChoice["target:".Length..]));
        var secondTargets = others.Where(candidate => candidate.Id != first.Id).ToArray();
        var secondChoice = await AskChoiceAsync(
            player,
            "缔盟：选择第二名交换手牌的角色",
            secondTargets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（手牌 {candidate.Hand.Count}）")).ToArray(),
            cancellationToken);
        if (secondChoice is null)
        {
            return;
        }

        var second = State.Player(int.Parse(secondChoice["target:".Length..]));
        var cost = Math.Abs(first.Hand.Count - second.Hand.Count);
        if (cost > player.Hand.Count)
        {
            State.Log.Add($"Player {player.Id} cannot use [缔盟]: needs to discard {cost} cards but hand has {player.Hand.Count}.");
            return;
        }

        if (cost > 0)
        {
            var selected = await AskChooseCardsAsync(
                new ChooseCardsRequest
                {
                    PlayerId = player.Id,
                    Prompt = $"缔盟：请弃置 {cost} 张手牌作为代价",
                    CandidateCardIds = player.Hand.ToArray(),
                    MinCount = cost,
                    MaxCount = cost,
                    AllowCancel = true,
                },
                cancellationToken);
            if (selected.Count != cost)
            {
                return;
            }

            foreach (var cardId in selected)
            {
                DiscardFromHand(player.Id, cardId);
            }
        }

        var firstHand = first.Hand.ToList();
        var secondHand = second.Hand.ToList();
        first.Hand.Clear();
        first.Hand.AddRange(secondHand);
        second.Hand.Clear();
        second.Hand.AddRange(firstHand);
        player.UsedSkillsThisTurn.Add("缔盟");
        State.Log.Add(
            $"Player {player.Id} uses [缔盟]: players {first.Id} and {second.Id} swap hands (cost {cost}).");
    }

    /// <summary>祝融·烈刃：使用【杀】造成伤害后，可与目标拼点；赢则获得其一张牌。</summary>
    internal async Task TryLierenAsync(PlayerState source, PlayerState target, CancellationToken cancellationToken)
    {
        if (!source.Alive || !target.Alive || !source.Skills.Contains("烈刃") ||
            !HasAnyZoneCards(target))
        {
            return;
        }

        var accepted = await AskYesNoAsync(
            source,
            $"烈刃：是否与 {target.Name} 拼点？若你赢，你获得其一张牌。",
            cancellationToken);
        if (!accepted)
        {
            return;
        }

        var won = await PindianAsync(source, target, cancellationToken);
        if (won != true || !source.Alive || !HasAnyZoneCards(target))
        {
            return;
        }

        var chosen = await AskTargetCardAsync(source, target, cancellationToken);
        var cardId = TakeTargetCard(target, chosen);
        source.Hand.Add(cardId);
        State.Log.Add($"Player {source.Id} uses [烈刃] and obtains card {cardId} from player {target.Id}.");
    }
}
