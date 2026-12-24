using Sanguosha.Core.Actions;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Skills.Active;

/// <summary>孙尚香·结姻：出牌阶段限一次，你可以弃置两张手牌并选择一名已受伤的男性角色，你与其各回复 1 点体力。</summary>
public sealed class JieyinSkill : ActiveSkill
{
    public override string Name => "结姻";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        owner.Hand.Count >= 2 &&
        engine.State.AlivePlayers.Any(candidate =>
            candidate.Hp < candidate.MaxHp && !GeneralCatalog.IsFemale(candidate.GeneralId));

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "结姻：弃置两张手牌，你与一名已受伤的男性角色各回复 1 点体力";

    public override async Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken)
    {
        if (owner.UsedSkillsThisTurn.Contains(Name))
        {
            throw new GameRuleException("结姻 may only be used once per play phase.");
        }

        var target = await engine.ChooseWoundedTargetAsync(
            owner,
            "结姻：请选择一名已受伤的男性角色（弃置两张手牌，你与其各回复 1 点体力）",
            requireMale: true,
            cancellationToken);
        if (target is null || owner.Hand.Count < 2)
        {
            return;
        }

        var selected = await engine.AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = owner.Id,
                Prompt = $"结姻：请选择两张手牌弃置，你与 {target.Name} 各回复 1 点体力",
                CandidateCardIds = owner.Hand.ToArray(),
                MinCount = 2,
                MaxCount = 2,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count < 2)
        {
            return;
        }

        await engine.ExecuteAsync(MoveCardsAction.DiscardFromHand(owner.Id, selected), cancellationToken);
        await engine.ExecuteAsync(new RecoverHpAction(owner.Id, 1, owner.Id), cancellationToken);
        await engine.ExecuteAsync(new RecoverHpAction(target.Id, 1, owner.Id), cancellationToken);
        owner.UsedSkillsThisTurn.Add(Name);
        engine.State.Log.Add($"Player {owner.Id} uses [结姻] with player {target.Id}.");
    }
}
