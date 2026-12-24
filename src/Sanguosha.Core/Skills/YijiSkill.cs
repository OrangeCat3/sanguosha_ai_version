using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>
/// 郭嘉·遗计：每受到 1 点伤害后，可以摸两张牌。简化：两张牌都归郭嘉自己摸。
/// </summary>
public sealed class YijiSkill : Skill
{
    public override string Name => "遗计";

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
                $"遗计：是否摸两张牌？（第 {point} 点伤害）",
                cancellationToken);
            if (!accepted)
            {
                continue;
            }

            await engine.DrawCardsAsync(owner.Id, 2, cancellationToken);
            engine.State.Log.Add($"Player {owner.Id} uses [遗计] (damage point {point}) and draws 2 cards.");
        }
    }
}
