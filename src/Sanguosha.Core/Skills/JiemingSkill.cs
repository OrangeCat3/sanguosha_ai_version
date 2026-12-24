using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>荀彧·节命：每受到 1 点伤害后，可令一名角色将手牌补至其体力上限（至多摸 5 张）。</summary>
public sealed class JiemingSkill : Skill
{
    public override string Name => "节命";

    public override IReadOnlyCollection<GameEventType> TriggerEvents => [GameEventType.Damaged];

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        owner.Alive &&
        owner.Id == gameEvent.Target?.Id &&
        gameEvent.Amount >= 1 &&
        engine.State.AlivePlayers.Any(candidate => candidate.Hand.Count < candidate.MaxHp);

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
                $"节命：是否令一名角色将手牌补至体力上限（至多摸五张）？（第 {point} 点伤害）",
                cancellationToken);
            if (!accepted)
            {
                continue;
            }

            var targets = engine.State.AlivePlayers
                .Where(candidate => candidate.Hand.Count < candidate.MaxHp)
                .OrderBy(candidate => candidate.Seat)
                .ToArray();
            if (targets.Length == 0)
            {
                continue;
            }

            var choice = await engine.AskChoiceAsync(
                owner,
                "节命：选择一名角色，将手牌补至体力上限（至多摸五张）",
                targets.Select(candidate => new DecisionOption(
                    $"target:{candidate.Id}",
                    $"{candidate.Name}（手牌 {candidate.Hand.Count}/{candidate.MaxHp}）")).ToArray(),
                cancellationToken);
            if (choice is null)
            {
                continue;
            }

            var target = engine.State.Player(int.Parse(choice["target:".Length..]));
            var toDraw = Math.Min(5, Math.Max(0, target.MaxHp - target.Hand.Count));
            if (toDraw <= 0)
            {
                continue;
            }

            await engine.DrawCardsAsync(target.Id, toDraw, cancellationToken);
            engine.State.Log.Add(
                $"Player {owner.Id} uses [节命] on player {target.Id}, who draws {toDraw} card(s).");
        }
    }
}
