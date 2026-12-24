using Sanguosha.Core.Actions;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Active;

/// <summary>孙权·制衡：出牌阶段限一次，你可以弃置任意张牌，然后摸等量的牌。</summary>
public sealed class ZhihengSkill : ActiveSkill
{
    public override string Name => "制衡";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        (owner.Hand.Count > 0 || owner.Equipment.Count > 0);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "制衡：弃置任意张牌（手牌或装备），然后摸等量的牌";

    public override async Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken)
    {
        if (owner.UsedSkillsThisTurn.Contains(Name))
        {
            throw new GameRuleException("制衡 may only be used once per play phase.");
        }

        var candidates = owner.Hand.Concat(owner.Equipment.Values).ToArray();
        if (candidates.Length == 0)
        {
            return;
        }

        var selected = await engine.AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = owner.Id,
                Prompt = "制衡：请选择要弃置的牌（手牌或装备），然后摸等量的牌",
                CandidateCardIds = candidates,
                MinCount = 1,
                MaxCount = candidates.Length,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count == 0)
        {
            return;
        }

        var handIds = selected.Where(id => owner.Hand.Contains(id)).ToArray();
        var equipIds = selected.Where(id => !handIds.Contains(id)).ToArray();

        if (handIds.Length > 0)
        {
            await engine.ExecuteAsync(MoveCardsAction.DiscardFromHand(owner.Id, handIds), cancellationToken);
        }

        if (equipIds.Length > 0)
        {
            await engine.ExecuteAsync(
                new MoveCardsAction(
                    equipIds,
                    CardZone.Equipment,
                    CardZone.DiscardPile,
                    fromPlayerId: owner.Id,
                    reason: CardMoveReason.Discard),
                cancellationToken);
        }

        owner.UsedSkillsThisTurn.Add(Name);
        engine.State.Log.Add($"Player {owner.Id} uses [制衡], discards {selected.Count} cards and draws {selected.Count}.");
        await engine.ExecuteAsync(new DrawCardsAction(owner.Id, selected.Count, owner.Id), cancellationToken);
    }
}
