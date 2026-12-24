using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>郭嘉·天妒：在自己的判定牌生效后，你可以获得此判定牌。</summary>
public sealed class TianduSkill : Skill
{
    public override string Name => "天妒";

    public override IReadOnlyCollection<GameEventType> TriggerEvents => [GameEventType.JudgeFinished];

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        owner.Alive &&
        owner.Id == gameEvent.Target?.Id &&
        gameEvent.CardId is { } cardId &&
        engine.State.ProcessingArea.Contains(cardId);

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var cardId = gameEvent.CardId!.Value;
        var judgeInfo = engine.FormatJudgmentCardPrompt(gameEvent);
        var accepted = await engine.AskYesNoAsync(
            owner,
            $"天妒（{judgeInfo}）：是否获得你的这张判定牌？",
            cancellationToken);
        if (!accepted)
        {
            return;
        }

        if (engine.State.ProcessingArea.Remove(cardId))
        {
            owner.Hand.Add(cardId);
            engine.State.Log.Add($"Player {owner.Id} uses [天妒] to obtain judgment card {cardId}.");
        }
    }
}
