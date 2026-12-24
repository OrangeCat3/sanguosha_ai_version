using Sanguosha.Core.Cards;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>徐庶·无言：锁定技，你防止你造成或受到的锦囊牌伤害。</summary>
public sealed class WuyanSkill : Skill
{
    public override string Name => "无言";

    public override int Priority => 5;

    public override IReadOnlyCollection<GameEventType> TriggerEvents => [GameEventType.BeforeDamage];

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent)
    {
        if (gameEvent.Target is not { Alive: true } target || gameEvent.Amount <= 0)
        {
            return false;
        }

        if (target.Id != owner.Id && gameEvent.Source?.Id != owner.Id)
        {
            return false;
        }

        if (gameEvent.CardId is not { } causeId ||
            !engine.State.Cards.TryGetValue(causeId, out var causeCard))
        {
            return false;
        }

        return CardCatalog.Get(causeCard.DefinitionId).Category is CardCategory.Trick or CardCategory.DelayedTrick;
    }

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var target = gameEvent.Target!;
        gameEvent.Cancel = true;
        engine.State.Log.Add(
            $"[无言] prevents trick damage ({gameEvent.Amount}) between player {gameEvent.Source?.Id.ToString() ?? "none"} and player {target.Id}.");
        return Task.CompletedTask;
    }
}
