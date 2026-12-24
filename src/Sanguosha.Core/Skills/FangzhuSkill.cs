using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>曹丕·放逐：每受到 1 点伤害后，可令一名其他角色摸 X 张牌并翻面（X 为己损失体力）。</summary>
public sealed class FangzhuSkill : Skill
{
    public override string Name => "放逐";

    public override IReadOnlyCollection<GameEventType> TriggerEvents => [GameEventType.Damaged];

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        owner.Alive &&
        owner.Id == gameEvent.Target?.Id &&
        gameEvent.Amount >= 1 &&
        engine.State.AlivePlayers.Any(candidate => candidate.Id != owner.Id);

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
                $"放逐：是否令一名其他角色摸牌并翻面？（第 {point} 点伤害）",
                cancellationToken);
            if (!accepted)
            {
                continue;
            }

            var targets = engine.State.AlivePlayers
                .Where(candidate => candidate.Id != owner.Id)
                .OrderBy(candidate => candidate.Seat)
                .ToArray();
            if (targets.Length == 0)
            {
                continue;
            }

            var choice = await engine.AskChoiceAsync(
                owner,
                "放逐：选择一名其他角色摸牌并翻面",
                targets.Select(candidate => new DecisionOption(
                    $"target:{candidate.Id}",
                    candidate.Name)).ToArray(),
                cancellationToken);
            if (choice is null)
            {
                continue;
            }

            var target = engine.State.Player(int.Parse(choice["target:".Length..]));
            var drawCount = Math.Max(0, owner.MaxHp - owner.Hp);
            if (drawCount > 0)
            {
                await engine.DrawCardsAsync(target.Id, drawCount, cancellationToken);
            }

            target.Flags.Add("翻面");
            engine.State.Log.Add(
                $"Player {owner.Id} uses [放逐] on player {target.Id}: draws {drawCount} card(s) and is flipped face down.");
        }
    }
}
