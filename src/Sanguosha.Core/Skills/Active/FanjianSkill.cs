using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Active;

/// <summary>周瑜·反间：出牌阶段限一次，你可以令一名其他角色猜一种花色并获得你的一张手牌；若花色不同，你对其造成 1 点伤害。</summary>
public sealed class FanjianSkill : ActiveSkill
{
    public override string Name => "反间";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        owner.Hand.Count > 0 &&
        engine.State.AlivePlayers.Any(candidate => candidate.Id != owner.Id);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "反间：令一名其他角色猜一种花色，然后获得你的一张手牌；若花色不同则其受到 1 点伤害";

    public override async Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken)
    {
        if (owner.UsedSkillsThisTurn.Contains(Name))
        {
            throw new GameRuleException("反间 may only be used once per play phase.");
        }

        if (owner.Hand.Count == 0)
        {
            return;
        }

        var targets = engine.State.AlivePlayers
            .Where(candidate => candidate.Id != owner.Id)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        var targetChoice = await engine.AskChoiceAsync(
            owner,
            "反间：选择一名其他角色",
            targets.Select(target => new DecisionOption($"target:{target.Id}", target.Name)).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var target = engine.State.Player(int.Parse(targetChoice["target:".Length..]));
        var suitOptions = new[]
        {
            Suit.Spade, Suit.Heart, Suit.Club, Suit.Diamond,
        }.Select(suit => new DecisionOption($"suit:{suit}", GameEngine.SuitLabel(suit))).ToArray();
        var suitChoice = await engine.AskChoiceAsync(
            target,
            $"反间：{owner.Name} 发动了反间，请猜一种花色",
            suitOptions,
            cancellationToken,
            allowCancel: false);
        if (suitChoice is null)
        {
            suitChoice = suitOptions[0].Id;
        }

        var guessedSuit = Enum.Parse<Suit>(suitChoice["suit:".Length..]);
        var selected = await engine.AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = owner.Id,
                Prompt = $"反间：选择一张手牌交给 {target.Name} 并展示",
                CandidateCardIds = owner.Hand.ToArray(),
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = false,
            },
            cancellationToken);
        if (selected.Count != 1)
        {
            return;
        }

        var cardId = selected[0];
        var moved = await engine.ExecuteAsync(
            MoveCardsAction.GiveCards(owner.Id, target.Id, [cardId]),
            cancellationToken);
        if (moved.Count == 0)
        {
            return;
        }

        var card = engine.State.Card(cardId);
        var definition = CardCatalog.Get(card.DefinitionId);
        owner.UsedSkillsThisTurn.Add(Name);
        engine.State.Log.Add(
            $"Player {owner.Id} uses [反间] on player {target.Id}: guessed {guessedSuit}, " +
            $"revealed {card.Suit} [{definition.Name}].");
        if (card.Suit != guessedSuit)
        {
            await engine.ExecuteAsync(
                new DealDamageAction(owner.Id, target.Id, 1, DamageNature.Normal),
                cancellationToken);
        }
    }
}
