using Sanguosha.Core.Actions;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Active;

/// <summary>神吕蒙·攻心：出牌阶段限一次，观看一名其他角色的手牌，可展示其中一张红桃牌并弃置或置于牌堆顶。</summary>
public sealed class GongxinSkill : ActiveSkill
{
    public override string Name => "攻心";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        engine.State.AlivePlayers.Any(candidate => candidate.Id != owner.Id && candidate.Hand.Count > 0);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "攻心：观看一名其他角色的手牌，可展示其中一张红桃牌并弃置或置于牌堆顶";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteGongxinAsync(owner, cancellationToken);
}

/// <summary>神周瑜·业炎（限定技）：选择小业炎或大业炎，对至多三名角色造成火焰伤害。</summary>
public sealed class YeyanSkill : ActiveSkill
{
    public override string Name => "业炎";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.Flags.Contains("业炎已用") && engine.State.AlivePlayers.Any();

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "业炎（限定技）：选择小业炎或大业炎";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteYeyanAsync(owner, cancellationToken);
}

/// <summary>神吕布·无前：出牌阶段限一次，弃置 2 枚暴怒标记，本回合获得【无双】且目标防具无效。</summary>
public sealed class WuqianSkill : ActiveSkill
{
    public override string Name => "无前";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        owner.RageMarks >= 2 &&
        engine.State.AlivePlayers.Any(candidate => candidate.Id != owner.Id);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "无前：弃置 2 枚暴怒标记，选择一名角色（本回合获得【无双】且其防具无效）";

    public override async Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken)
    {
        if (owner.UsedSkillsThisTurn.Contains(Name))
        {
            throw new GameRuleException("无前 may only be used once per play phase.");
        }

        if (owner.RageMarks < 2)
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

        var choice = await engine.AskChoiceAsync(
            owner,
            "无前：弃置 2 枚暴怒标记，选择一名角色（本回合你获得【无双】且其防具无效）",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (choice is null)
        {
            return;
        }

        var target = engine.State.Player(int.Parse(choice["target:".Length..]));
        await engine.ExecuteAsync(new ChangeMarkAction(owner.Id, MarkKind.Rage, -2), cancellationToken);
        owner.Flags.Add("无前");
        owner.WuqianTargetId = target.Id;
        owner.UsedSkillsThisTurn.Add(Name);
        engine.State.Log.Add(
            $"Player {owner.Id} uses [无前], spends 2 rage marks, gains 无双 this turn and invalidates player {target.Id}'s armor.");
    }
}

/// <summary>神吕布·神愤：出牌阶段限一次，弃置 6 枚暴怒标记，对所有其他角色造成 1 点伤害并弃置其装备与 4 张手牌，然后你翻面。</summary>
public sealed class ShenfenSkill : ActiveSkill
{
    public override string Name => "神愤";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        owner.RageMarks >= 6 &&
        engine.State.AlivePlayers.Any(candidate => candidate.Id != owner.Id);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "神愤：弃置 6 枚暴怒标记，令所有其他角色各受 1 点伤害并弃置装备与 4 张手牌，然后你翻面";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteShenfenAsync(owner, cancellationToken);
}
