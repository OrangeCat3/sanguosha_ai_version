using Sanguosha.Core.Actions;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Skills.Active;

/// <summary>貂蝉·离间：出牌阶段限一次，你可以弃置一张牌，令两名其他男性角色视为进行【决斗】。</summary>
public sealed class LijianSkill : ActiveSkill
{
    public override string Name => "离间";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        (owner.Hand.Count > 0 || owner.Equipment.Count > 0) &&
        engine.State.AlivePlayers.Count(candidate =>
            candidate.Id != owner.Id &&
            candidate.Alive &&
            !GeneralCatalog.IsFemale(candidate.GeneralId)) >= 2;

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "离间：弃置一张牌，令两名其他男性角色进行【决斗】";

    public override async Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken)
    {
        if (owner.UsedSkillsThisTurn.Contains(Name))
        {
            throw new GameRuleException("离间 may only be used once per play phase.");
        }

        var males = engine.State.AlivePlayers
            .Where(candidate =>
                candidate.Id != owner.Id &&
                !GeneralCatalog.IsFemale(candidate.GeneralId))
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (males.Length < 2)
        {
            return;
        }

        var userChoice = await engine.AskChoiceAsync(
            owner,
            "离间：选择视为使用【决斗】的男性角色",
            males.Select(candidate => new DecisionOption(
                $"user:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (userChoice is null)
        {
            return;
        }

        var user = engine.State.Player(int.Parse(userChoice["user:".Length..]));
        var targets = males
            .Where(candidate => candidate.Id != user.Id && !engine.IsKongchengProtected(candidate))
            .ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        var targetChoice = await engine.AskChoiceAsync(
            owner,
            "离间：选择【决斗】的目标男性角色",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var target = engine.State.Player(int.Parse(targetChoice["target:".Length..]));
        var costCandidates = owner.Hand.Concat(owner.Equipment.Values).ToArray();
        if (costCandidates.Length == 0)
        {
            return;
        }

        var selectedCost = await engine.AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = owner.Id,
                Prompt = "离间：请弃置一张牌（手牌或装备）作为代价",
                CandidateCardIds = costCandidates,
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (selectedCost.Count != 1)
        {
            return;
        }

        var costCardId = selectedCost[0];
        var fromZone = owner.Hand.Contains(costCardId) ? CardZone.Hand : CardZone.Equipment;
        var moved = await engine.ExecuteAsync(
            new MoveCardsAction(
                [costCardId],
                fromZone,
                CardZone.DiscardPile,
                fromPlayerId: owner.Id,
                reason: CardMoveReason.Discard),
            cancellationToken);
        if (moved.Count == 0)
        {
            return;
        }

        owner.UsedSkillsThisTurn.Add(Name);
        engine.State.Log.Add(
            $"Player {owner.Id} uses [离间], discarding card {costCardId}: " +
            $"player {user.Id} duels player {target.Id}.");
        await engine.ResolveDuelAsync(user, target, -1, cancellationToken);
        engine.DiscardProcessingArea();
    }
}
