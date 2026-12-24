using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>夏侯惇·刚烈：受到伤害后，可以进行判定；若结果不为红桃，伤害来源弃两张手牌或受到 1 点伤害。</summary>
public sealed class GanglieSkill : Skill
{
    public override string Name => "刚烈";

    public override IReadOnlyCollection<GameEventType> TriggerEvents => [GameEventType.Damaged];

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        owner.Alive &&
        owner.Id == gameEvent.Target?.Id &&
        gameEvent.Source is { Alive: true } source &&
        source.Id != owner.Id;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var source = gameEvent.Source!;
        var accepted = await engine.AskYesNoAsync(
            owner,
            "刚烈：是否进行判定？若结果不为红桃，伤害来源须弃两张手牌或受到 1 点伤害。",
            cancellationToken);
        if (!accepted)
        {
            return;
        }

        var judgment = await engine.JudgeAsync(owner, cancellationToken, "刚烈");
        var effectiveSuit = engine.GetEffectiveSuit(owner, judgment.Suit);
        engine.DiscardJudgmentCardFromProcessing(owner, judgment.CardId);
        engine.State.Log.Add(
            $"Player {owner.Id} uses [刚烈] judgment: {effectiveSuit} {judgment.Rank}.");
        if (effectiveSuit == Suit.Heart || !source.Alive || !owner.Alive)
        {
            return;
        }

        if (source.Hand.Count >= 2)
        {
            var choice = await engine.AskChoiceAsync(
                source,
                "刚烈：请弃置两张手牌，否则受到 1 点伤害。",
                [
                    new DecisionOption("discard", "弃置两张手牌"),
                    new DecisionOption("damage", "受到 1 点伤害"),
                ],
                cancellationToken);
            if (choice == "discard")
            {
                var selected = await engine.AskChooseCardsAsync(
                    new ChooseCardsRequest
                    {
                        PlayerId = source.Id,
                        Prompt = "刚烈：请选择两张手牌弃置",
                        CandidateCardIds = source.Hand.ToArray(),
                        MinCount = 2,
                        MaxCount = 2,
                        AllowCancel = true,
                    },
                    cancellationToken);
                if (selected.Count == 2)
                {
                    foreach (var cardId in selected)
                    {
                        engine.DiscardFromHand(source.Id, cardId);
                    }

                    engine.State.Log.Add($"Player {source.Id} discards 2 cards for [刚烈].");
                    return;
                }
            }
        }

        await engine.DealDamageAsync(
            owner.Id,
            source.Id,
            1,
            DamageNature.Normal,
            cancellationToken);
    }
}
