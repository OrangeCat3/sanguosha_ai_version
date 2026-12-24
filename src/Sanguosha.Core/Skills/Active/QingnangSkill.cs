using Sanguosha.Core.Actions;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Active;

/// <summary>华佗·青囊：出牌阶段限一次，你可以弃置一张手牌并选择一名已受伤的角色，令其回复 1 点体力。</summary>
public sealed class QingnangSkill : ActiveSkill
{
    public override string Name => "青囊";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        owner.Hand.Count > 0 &&
        engine.State.AlivePlayers.Any(candidate => candidate.Hp < candidate.MaxHp);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "青囊：弃置一张手牌，令一名已受伤的角色回复 1 点体力";

    public override async Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken)
    {
        if (owner.UsedSkillsThisTurn.Contains(Name))
        {
            throw new GameRuleException("青囊 may only be used once per play phase.");
        }

        var target = await engine.ChooseWoundedTargetAsync(
            owner,
            "青囊：请选择一名已受伤的角色（弃置一张手牌，令其回复 1 点体力）",
            requireMale: false,
            cancellationToken);
        if (target is null || owner.Hand.Count == 0)
        {
            return;
        }

        var selected = await engine.AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = owner.Id,
                Prompt = $"青囊：请弃置一张手牌，令 {target.Name} 回复 1 点体力",
                CandidateCardIds = owner.Hand.ToArray(),
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count == 0)
        {
            return;
        }

        await engine.ExecuteAsync(MoveCardsAction.DiscardFromHand(owner.Id, selected), cancellationToken);
        await engine.ExecuteAsync(new RecoverHpAction(target.Id, 1, owner.Id), cancellationToken);
        owner.UsedSkillsThisTurn.Add(Name);
        engine.State.Log.Add($"Player {owner.Id} uses [青囊] on player {target.Id}.");
    }
}
