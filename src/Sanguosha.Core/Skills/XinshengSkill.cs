using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>左慈·新生：每受到 1 点伤害后，你可以获得一张新的化身武将牌。</summary>
public sealed class XinshengSkill : Skill
{
    public override string Name => "新生";

    public override IReadOnlyCollection<GameEventType> TriggerEvents => [GameEventType.Damaged];

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        owner.Alive &&
        owner.Id == gameEvent.Target?.Id &&
        gameEvent.Amount >= 1;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        for (var point = 1; point <= gameEvent.Amount; point++)
        {
            var accepted = await engine.AskYesNoAsync(
                owner,
                $"新生：是否获得一张新的化身牌？（第 {point} 点伤害）",
                cancellationToken);
            if (!accepted)
            {
                continue;
            }

            var general = HuashenSkillPool.GrantHuashenGeneral(engine.State, owner, engine.State.Random);
            if (general is null)
            {
                continue;
            }

            var eligibleSkills = HuashenSkillPool.GetEligibleSkills(general);
            if (owner.ActiveHuashenSkill is null && eligibleSkills.Count > 0)
            {
                HuashenSkillPool.ActivateSkill(engine.State, owner, general.Id, eligibleSkills[0]);
            }

            engine.State.Log.Add(
                $"Player {owner.Id} uses [新生] and gains huashen card [{general.Name}] ({string.Join("、", eligibleSkills)}).");
        }
    }
}
