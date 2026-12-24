using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>
/// 法正·恩怨（怨）：每当你受到 1 点伤害后，伤害来源须交给你一张红桃手牌，否则失去 1 点体力。
/// </summary>
public sealed class EnyuanSkill : Skill
{
    public override string Name => "恩怨";

    public override IReadOnlyCollection<GameEventType> TriggerEvents => [GameEventType.Damaged];

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        owner.Alive &&
        owner.Id == gameEvent.Target?.Id &&
        gameEvent.Source is { Alive: true } source &&
        source.Id != owner.Id &&
        gameEvent.Amount >= 1;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var source = gameEvent.Source!;
        for (var point = 1; point <= gameEvent.Amount; point++)
        {
            if (!owner.Alive || !source.Alive || engine.State.Winner != GameWinner.None)
            {
                break;
            }

            var use = await engine.AskYesNoAsync(
                owner,
                $"恩怨：是否令 {source.Name} 交给你一张红桃手牌，否则失去 1 点体力？（第 {point} 点伤害）",
                cancellationToken);
            if (!use)
            {
                continue;
            }

            var heartCards = source.Hand
                .Where(cardId => engine.State.Card(cardId).Suit == Suit.Heart)
                .ToArray();
            if (heartCards.Length > 0)
            {
                var selected = await engine.AskChooseCardsAsync(
                    new ChooseCardsRequest
                    {
                        PlayerId = source.Id,
                        Prompt = $"恩怨：请交给 {owner.Name} 一张红桃手牌，否则失去 1 点体力",
                        CandidateCardIds = heartCards,
                        MinCount = 1,
                        MaxCount = 1,
                        AllowCancel = true,
                    },
                    cancellationToken);
                if (selected.Count == 1 && source.Hand.Remove(selected[0]))
                {
                    owner.Hand.Add(selected[0]);
                    engine.State.Log.Add(
                        $"Player {source.Id} gives heart card {selected[0]} to player {owner.Id} due to [恩怨].");
                    continue;
                }
            }

            engine.State.Log.Add($"Player {source.Id} loses 1 HP due to player {owner.Id}'s [恩怨].");
            await engine.LoseHpAsync(source, 1, owner.Id, cancellationToken);
        }
    }
}
