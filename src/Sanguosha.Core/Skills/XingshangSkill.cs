using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>曹丕·行殇：其他角色死亡时，可以获得其所有牌。</summary>
public sealed class XingshangSkill : Skill
{
    public override string Name => "行殇";

    public override IReadOnlyCollection<GameEventType> TriggerEvents => [GameEventType.Death];

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        owner.Alive &&
        gameEvent.Target is { } victim &&
        victim.Id != owner.Id &&
        (victim.Hand.Count > 0 || victim.Equipment.Count > 0 || victim.JudgmentArea.Count > 0);

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var victim = gameEvent.Target!;
        var accepted = await engine.AskYesNoAsync(
            owner,
            $"行殇：是否获得 {victim.Name} 的所有牌？",
            cancellationToken);
        if (!accepted)
        {
            return;
        }

        var count = victim.Hand.Count + victim.Equipment.Count + victim.JudgmentArea.Count;
        owner.Hand.AddRange(victim.Hand);
        victim.Hand.Clear();
        owner.Hand.AddRange(victim.Equipment.Values);
        victim.Equipment.Clear();
        owner.Hand.AddRange(victim.JudgmentArea);
        victim.JudgmentArea.Clear();
        engine.State.Log.Add($"Player {owner.Id} uses [行殇] and obtains {count} card(s) from player {victim.Id}.");
    }
}
