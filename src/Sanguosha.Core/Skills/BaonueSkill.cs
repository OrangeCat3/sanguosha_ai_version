using Sanguosha.Core.Cards;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Skills;

/// <summary>董卓·暴虐（主公技）：其他群势力角色造成伤害后，可判定；若为黑桃则回复 1 点体力。</summary>
public sealed class BaonueSkill : Skill
{
    public override string Name => "暴虐";

    public override IReadOnlyCollection<GameEventType> TriggerEvents => [GameEventType.Damaged];

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        owner.Alive &&
        owner.IsLord &&
        owner.Skills.Contains("暴虐") &&
        gameEvent.Amount >= 1 &&
        gameEvent.Source is { Alive: true } source &&
        source.Id != owner.Id &&
        source.Kingdom == Kingdom.Qun;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var accepted = await engine.AskYesNoAsync(
            owner,
            "暴虐：是否进行判定？若为黑桃，你回复 1 点体力。",
            cancellationToken);
        if (!accepted)
        {
            return;
        }

        var judgment = await engine.JudgeAsync(owner, cancellationToken, "暴虐");
        var effectiveSuit = engine.GetEffectiveSuit(owner, judgment.Suit);
        engine.DiscardJudgmentCardFromProcessing(owner, judgment.CardId);
        engine.State.Log.Add(
            $"Player {owner.Id} uses [暴虐] judgment: {effectiveSuit} {judgment.Rank}.");
        if (effectiveSuit == Suit.Spade && owner.Hp < owner.MaxHp)
        {
            owner.Hp++;
        }
    }
}
