using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Skills.Triggers;

/// <summary>
/// 左慈·化身（完整 OL 规则）：游戏开始时随机获得 2 张化身武将牌并激活其中 1 个技能（同时切换势力）；
/// 开局首回合前及你的准备阶段/结束阶段，可从已持有的所有化身牌中切换当前生效的化身技能。
/// </summary>
public sealed class HuashenSkill : Skill
{
    private static readonly GameEventType[] Events =
    [
        GameEventType.GameStart,
        GameEventType.MatchStart,
        GameEventType.PreparePhaseStart,
        GameEventType.TurnEnd,
    ];

    public override string Name => "化身";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent)
    {
        if (!owner.Alive || engine.State.Winner != GameWinner.None)
        {
            return false;
        }

        return gameEvent.Type switch
        {
            GameEventType.GameStart => true,
            GameEventType.MatchStart => HuashenSkillPool.GetSwitchableOptions(owner).Count >= 2,
            GameEventType.PreparePhaseStart or GameEventType.TurnEnd =>
                ReferenceEquals(gameEvent.Target, owner) &&
                HuashenSkillPool.GetSwitchableOptions(owner).Count >= 2,
            _ => false,
        };
    }

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (gameEvent.Type == GameEventType.GameStart)
        {
            var drawn = new List<GeneralDefinition>();
            for (var i = 0; i < 2; i++)
            {
                var general = HuashenSkillPool.GrantHuashenGeneral(engine.State, owner, engine.State.Random);
                if (general is not null)
                {
                    drawn.Add(general);
                }
            }

            if (drawn.Count > 0)
            {
                var firstGeneral = drawn[0];
                var firstSkill = HuashenSkillPool.GetEligibleSkills(firstGeneral)[0];
                HuashenSkillPool.ActivateSkill(engine.State, owner, firstGeneral.Id, firstSkill);
                var names = string.Join("、", drawn.Select(general => general.Name));
                engine.State.Log.Add(
                    $"Player {owner.Id} uses [化身] at game start, gains {drawn.Count} huashen card(s) ({names}), and activates [{firstSkill}].");
            }

            return;
        }

        var switchOptions = HuashenSkillPool.GetSwitchableOptions(owner);
        if (switchOptions.Count < 2)
        {
            return;
        }

        var heldSummary = string.Join(
            "、",
            owner.HuashenGenerals.Select(id => GeneralCatalog.Get(id).Name));
        var prompt = gameEvent.Type == GameEventType.MatchStart
            ? $"化身（开局）：已获化身【{heldSummary}】，当前化身【{owner.ActiveHuashenSkill}】，是否更换生效的化身技能？"
            : $"化身：已获化身【{heldSummary}】，当前化身【{owner.ActiveHuashenSkill}】，是否切换化身技能？";
        var accepted = await engine.AskYesNoAsync(owner, prompt, cancellationToken);
        if (!accepted)
        {
            return;
        }

        var decisionOptions = switchOptions
            .Select(entry => new DecisionOption(
                $"huashen:{entry.General.Id}:{entry.Skill}",
                $"{entry.General.Name} · 【{entry.Skill}】" +
                (string.Equals(entry.Skill, owner.ActiveHuashenSkill, StringComparison.Ordinal) ? "（当前）" : string.Empty)))
            .ToArray();
        var choice = await engine.AskChoiceAsync(
            owner,
            "化身：请选择要激活的化身武将技能",
            decisionOptions,
            cancellationToken);
        if (choice is null || !choice.StartsWith("huashen:", StringComparison.Ordinal))
        {
            return;
        }

        var parts = choice.Split(':', 3);
        if (parts.Length != 3)
        {
            return;
        }

        var chosenGeneralId = parts[1];
        var chosenSkill = parts[2];
        if (string.Equals(chosenGeneralId, owner.ActiveHuashenGeneralId, StringComparison.Ordinal) &&
            string.Equals(chosenSkill, owner.ActiveHuashenSkill, StringComparison.Ordinal))
        {
            return;
        }

        var previousSkill = owner.ActiveHuashenSkill;
        HuashenSkillPool.ActivateSkill(engine.State, owner, chosenGeneralId, chosenSkill);
        engine.State.Log.Add(
            $"Player {owner.Id} uses [化身] to switch skill from [{previousSkill}] to [{chosenSkill}] ({GeneralCatalog.Get(chosenGeneralId).Name}).");
    }
}
