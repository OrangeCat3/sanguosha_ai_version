using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>张角·鬼道：在一名角色的判定牌生效前，可以打出一张黑色牌（手牌或装备区）替换之，然后获得原判定牌。</summary>
public sealed class GuidaoSkill : Skill
{
    public override string Name => "鬼道";

    public override IReadOnlyCollection<GameEventType> TriggerEvents => [GameEventType.Judging];

    private static int[] GetBlackCandidates(GameEngine engine, PlayerState owner) =>
        owner.Hand
            .Concat(owner.Equipment.Values)
            .Where(cardId => engine.State.Card(cardId).Color == CardColor.Black)
            .ToArray();

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        owner.Alive &&
        GetBlackCandidates(engine, owner).Length > 0 &&
        gameEvent.CardId is { } cardId &&
        engine.State.ProcessingArea.Contains(cardId);

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (gameEvent.CardId is not { } currentCardId ||
            !engine.State.ProcessingArea.Contains(currentCardId))
        {
            return;
        }

        var blackCards = GetBlackCandidates(engine, owner);
        if (blackCards.Length == 0)
        {
            return;
        }

        var judgeInfo = engine.FormatJudgmentCardPrompt(gameEvent);
        var accepted = await engine.AskYesNoAsync(
            owner,
            $"鬼道（{judgeInfo}）：是否打出一张黑色牌（手牌或装备）替换之并获得原判定牌？",
            cancellationToken);
        if (!accepted)
        {
            return;
        }

        var latestBlack = GetBlackCandidates(engine, owner);
        if (latestBlack.Length == 0 ||
            gameEvent.CardId is not { } latestCardId ||
            !engine.State.ProcessingArea.Contains(latestCardId))
        {
            return;
        }

        var latestInfo = engine.FormatJudgmentCardPrompt(gameEvent);
        var selected = await engine.AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = owner.Id,
                Prompt = $"鬼道（{latestInfo}）：请选择一张黑色牌替换当前判定牌",
                CandidateCardIds = latestBlack,
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count != 1)
        {
            return;
        }

        var newCardId = selected[0];
        if (!engine.RemoveCardForJudgmentReplacement(owner, newCardId, allowEquipment: true))
        {
            return;
        }

        if (engine.State.ProcessingArea.Remove(latestCardId))
        {
            owner.Hand.Add(latestCardId);
        }

        engine.State.ProcessingArea.Add(newCardId);
        gameEvent.CardId = newCardId;
        engine.State.PendingJudgmentCardId = newCardId;
        var newCard = engine.State.Card(newCardId);
        engine.State.Log.Add(
            $"Player {owner.Id} uses [鬼道] and replaces judgment card {latestCardId} with " +
            $"[{CardCatalog.Get(newCard.DefinitionId).Name}] {newCard.Suit} {newCard.Rank} ({newCardId}) and obtains {latestCardId}.");
    }
}
