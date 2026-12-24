using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.ViewAs;

/// <summary>袁绍·乱击：出牌阶段，可将两张相同花色的手牌当【万箭齐发】使用。</summary>
public sealed class LuanjiSkill : ViewAsSkill
{
    public override string Name => "乱击";
    public override string Variant => "luanji";

    public override void AddMultiCardPlayPhaseOptions(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner)
    {
        if (owner.Hand.Count < 2)
        {
            return;
        }

        var hand = owner.Hand.ToArray();
        var wanjianDefinition = CardCatalog.Get("wanjian");
        for (var i = 0; i < hand.Length; i++)
        {
            for (var j = i + 1; j < hand.Length; j++)
            {
                var suit = engine.State.Card(hand[i]).Suit;
                if (suit != engine.State.Card(hand[j]).Suit)
                {
                    continue;
                }

                options.Add(GameEngine.CreateCardOption(
                    hand[i],
                    wanjianDefinition,
                    [],
                    $"乱击：将两张{GameEngine.SuitLabel(suit)}手牌当【万箭齐发】使用",
                    variant: Variant,
                    extraCardIds: [hand[j]]));
            }
        }
    }

    public override CardDefinition? ResolvePlayPhaseConversion(
        GameEngine engine,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition originalDefinition) =>
        CardCatalog.Get("wanjian");

    public override async Task<bool> TryExecuteMultiCardPlayAsync(
        GameEngine engine,
        PlayerState owner,
        PlayOption option,
        CancellationToken cancellationToken)
    {
        if (option.CardId is not { } firstId || option.ExtraCardIds.Count != 1)
        {
            throw new GameRuleException("乱击 requires exactly two hand cards.");
        }

        var secondId = option.ExtraCardIds[0];
        if (firstId == secondId ||
            !owner.Hand.Contains(firstId) ||
            !owner.Hand.Contains(secondId) ||
            engine.State.Card(firstId).Suit != engine.State.Card(secondId).Suit)
        {
            throw new GameRuleException("乱击 requires two hand cards of the same suit.");
        }

        engine.RemoveHandCard(owner, firstId);
        engine.RemoveHandCard(owner, secondId);
        engine.State.ProcessingArea.Add(firstId);
        engine.State.ProcessingArea.Add(secondId);
        engine.State.Log.Add(
            $"Player {owner.Id} uses [乱击]: cards {firstId},{secondId} count as [万箭齐发].");
        var targets = engine.AlivePlayersInActionOrderStartingFrom(owner.Id)
            .Where(target => target.Id != owner.Id)
            .ToArray();
        foreach (var target in targets)
        {
            if (!target.Alive)
            {
                continue;
            }

            if (await engine.AskNullificationAsync("万箭齐发", target, cancellationToken))
            {
                continue;
            }

            await engine.ResolveAoeTargetAsync(owner, target, "wanjian", firstId, cancellationToken);
            if (engine.State.Winner != GameWinner.None)
            {
                break;
            }
        }

        engine.DiscardProcessingArea();
        return true;
    }
}
