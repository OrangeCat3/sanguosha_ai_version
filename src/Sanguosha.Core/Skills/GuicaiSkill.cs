using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>司马懿·鬼才：在一名角色的判定牌生效前，可以打出一张手牌代替之。</summary>
public sealed class GuicaiSkill : Skill
{
    public override string Name => "鬼才";

    public override IReadOnlyCollection<GameEventType> TriggerEvents => [GameEventType.Judging];

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        owner.Alive &&
        owner.Hand.Count > 0 &&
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

        var judgeInfo = engine.FormatJudgmentCardPrompt(gameEvent);
        var accepted = await engine.AskYesNoAsync(
            owner,
            $"鬼才（{judgeInfo}）：是否打出一张手牌代替当前判定牌？",
            cancellationToken);
        if (!accepted)
        {
            return;
        }

        if (owner.Hand.Count == 0 ||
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
                Prompt = $"鬼才（{latestInfo}）：请选择一张手牌代替当前判定牌",
                CandidateCardIds = owner.Hand.ToArray(),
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
        if (!engine.RemoveCardForJudgmentReplacement(owner, newCardId, allowEquipment: false))
        {
            return;
        }

        engine.State.ProcessingArea.Remove(latestCardId);
        engine.State.DiscardPile.Add(latestCardId);
        engine.State.ProcessingArea.Add(newCardId);
        gameEvent.CardId = newCardId;
        engine.State.PendingJudgmentCardId = newCardId;
        var newCard = engine.State.Card(newCardId);
        engine.State.Log.Add(
            $"Player {owner.Id} uses [鬼才] and replaces judgment card {latestCardId} with " +
            $"[{CardCatalog.Get(newCard.DefinitionId).Name}] {newCard.Suit} {newCard.Rank} ({newCardId}).");
    }
}
