using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    /// <summary>结算单次屯田判定：可选发动，判定不为红桃则将判定牌置为“田”。</summary>
    internal async Task ResolveSingleTuntianJudgmentAsync(
        PlayerState player,
        CancellationToken cancellationToken,
        bool askOptional)
    {
        if (!player.Alive || State.Winner != GameWinner.None)
        {
            return;
        }

        if (askOptional)
        {
            var accepted = await AskYesNoAsync(
                player,
                "屯田：你于回合外失去了牌，是否进行判定？（非红桃置为『田』）",
                cancellationToken);
            if (!accepted)
            {
                return;
            }
        }

        var judgment = await JudgeAsync(player, cancellationToken, "屯田");
        var effectiveSuit = GetEffectiveSuit(player, judgment.Suit);
        if (effectiveSuit != Suit.Heart)
        {
            if (State.ProcessingArea.Remove(judgment.CardId))
            {
                player.TianCards.Add(judgment.CardId);
            }

            State.Log.Add(
                $"Player {player.Id} gains a [田] from [屯田] (judgment {effectiveSuit} {judgment.Rank}).");
        }
        else
        {
            DiscardJudgmentCardFromProcessing(player, judgment.CardId);
            State.Log.Add($"Player {player.Id}'s [屯田] judgment is a heart; no 田 is gained.");
        }
    }

    /// <summary>结算指定角色经由同步失牌路径积压的屯田判定。</summary>
    internal async Task ProcessPendingTuntianForPlayerAsync(PlayerState player, CancellationToken cancellationToken)
    {
        while (player.Alive && player.TuntianPending > 0 && State.Winner == GameWinner.None)
        {
            player.TuntianPending--;
            await ResolveSingleTuntianJudgmentAsync(player, cancellationToken, askOptional: false);
        }
    }

    /// <summary>邓艾·急袭：将一张“田”当【顺手牵羊】使用（距离 1、目标区域有牌且无谦逊）。</summary>
    internal async Task ExecuteJixiAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.TianCards.Count == 0)
        {
            return;
        }

        var targets = State.AlivePlayers
            .Where(candidate =>
                candidate.Id != player.Id &&
                !candidate.Skills.Contains("谦逊") &&
                HasAnyZoneCards(candidate) &&
                DistanceCalculator.Distance(State, player.Id, candidate.Id) <= 1)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        var targetChoice = await AskChoiceAsync(
            player,
            "急袭：选择一名其他角色作为【顺手牵羊】的目标",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var target = State.Player(int.Parse(targetChoice["target:".Length..]));
        var selectedTian = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = player.Id,
                Prompt = "急袭：请选择一张『田』当【顺手牵羊】使用",
                CandidateCardIds = player.TianCards.ToArray(),
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (selectedTian.Count != 1)
        {
            return;
        }

        var tianCardId = selectedTian[0];
        if (!player.TianCards.Remove(tianCardId))
        {
            return;
        }

        State.ProcessingArea.Add(tianCardId);
        State.Log.Add($"Player {player.Id} uses [急袭], treating tian card {tianCardId} as [顺手牵羊] on player {target.Id}.");
        if (await AskNullificationAsync("顺手牵羊", target, cancellationToken))
        {
            DiscardProcessingArea();
            return;
        }

        if (!HasAnyZoneCards(target))
        {
            State.Log.Add($"Player {target.Id} has no cards left after nullification; [急袭] has no effect.");
            DiscardProcessingArea();
            return;
        }

        var picked = await AskTargetCardAsync(player, target, cancellationToken);
        var cardId = TakeTargetCard(target, picked);
        player.Hand.Add(cardId);
        State.Log.Add($"Player {player.Id} obtains card {cardId} from player {target.Id} via [急袭].");
        DiscardProcessingArea();
    }
}
