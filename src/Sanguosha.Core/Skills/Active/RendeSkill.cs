using Sanguosha.Core.Actions;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Active;

/// <summary>刘备·仁德：出牌阶段，你可以将任意张手牌交给一名其他角色；本阶段首次给出至少两张时，你回复 1 点体力。</summary>
public sealed class RendeSkill : ActiveSkill
{
    public override string Name => "仁德";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        owner.Hand.Count > 0 &&
        engine.State.AlivePlayers.Any(candidate => candidate.Id != owner.Id);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "仁德：将任意张手牌交给一名其他角色（本阶段首次给到两张时回复 1 点体力）";

    public override async Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken)
    {
        if (owner.Hand.Count == 0)
        {
            return;
        }

        var targets = engine.State.AlivePlayers
            .Where(candidate => candidate.Id != owner.Id)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        var targetChoice = await engine.AskChoiceAsync(
            owner,
            "仁德：选择一名其他角色，将任意张手牌交给他",
            targets.Select(target => new DecisionOption(
                $"target:{target.Id}",
                $"{target.Name}（手牌 {target.Hand.Count} 张）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var target = engine.State.Player(int.Parse(targetChoice["target:".Length..]));
        var selected = await engine.AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = owner.Id,
                Prompt = $"仁德：选择要交给 {target.Name} 的手牌",
                CandidateCardIds = owner.Hand.ToArray(),
                MinCount = 1,
                MaxCount = owner.Hand.Count,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count == 0)
        {
            return;
        }

        var previousGiven = owner.RendeGivenThisTurn;
        var moved = await engine.ExecuteAsync(
            MoveCardsAction.GiveCards(owner.Id, target.Id, selected),
            cancellationToken);
        if (moved.Count == 0)
        {
            return;
        }

        owner.RendeGivenThisTurn += moved.Count;
        engine.State.Log.Add(
            $"Player {owner.Id} uses [仁德] and gives {moved.Count} card(s) to player {target.Id} " +
            $"(total this turn: {owner.RendeGivenThisTurn}).");
        if (previousGiven < 2 && owner.RendeGivenThisTurn >= 2)
        {
            await engine.ExecuteAsync(new RecoverHpAction(owner.Id, 1, owner.Id), cancellationToken);
        }
    }
}
