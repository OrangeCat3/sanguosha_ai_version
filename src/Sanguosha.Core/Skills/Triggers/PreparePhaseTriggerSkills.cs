using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Triggers;

/// <summary>孙坚·英魂：准备阶段若你已受伤，可令一名其他角色摸 X 弃 1 或摸 1 弃 X（X 为你已损失的体力值）。</summary>
public sealed class YinghunSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.PreparePhase];

    public override string Name => "英魂";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) && owner.Hp < owner.MaxHp;

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken) =>
        engine.TryUseYinghunAsync(owner, cancellationToken);
}

/// <summary>诸葛亮·观星：准备阶段观看牌堆顶 X 张牌（X 为存活人数，至多 5 张），分配回牌堆顶与牌堆底。</summary>
public sealed class GuanxingSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.PreparePhase];

    public override string Name => "观星";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) && engine.State.DrawPile.Count > 0;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var count = Math.Min(5, Math.Min(engine.State.AlivePlayers.Count(), engine.State.DrawPile.Count));
        if (count <= 0)
        {
            return;
        }

        var looked = await engine.ExecuteAsync(
            TakeFromDrawPileAction.RevealTop(count, sourceId: owner.Id, autoRefill: false),
            cancellationToken);
        if (looked.Count == 0)
        {
            return;
        }

        var remaining = looked.ToList();
        var putOnTop = new List<int>();
        while (remaining.Count > 0)
        {
            var options = remaining
                .Select(cardId =>
                {
                    var card = engine.State.Card(cardId);
                    var definition = CardCatalog.Get(card.DefinitionId);
                    return new DecisionOption(
                        $"guanxing:{cardId}",
                        $"{GameEngine.SuitLabel(card.Suit)} {GameEngine.RankLabel(card.Rank)} 【{definition.Name}】");
                })
                .Append(new DecisionOption("done", "其余牌置入牌堆底"))
                .ToArray();
            var choice = await engine.AskChoiceAsync(
                owner,
                "观星：选择一张牌依次放到牌堆顶（最后选择的在最上），或结束选择",
                options,
                cancellationToken);
            if (choice is null || choice == "done")
            {
                break;
            }

            if (!choice.StartsWith("guanxing:", StringComparison.Ordinal))
            {
                throw new InvalidDecisionException(owner.Id, $"Unexpected 观星 option '{choice}'.");
            }

            var cardId = int.Parse(choice["guanxing:".Length..]);
            if (remaining.Remove(cardId))
            {
                putOnTop.Add(cardId);
            }
        }

        engine.State.DrawPile.InsertRange(0, putOnTop);
        engine.State.DrawPile.AddRange(remaining);
        engine.State.Log.Add(
            $"Player {owner.Id} uses [观星]: {putOnTop.Count} card(s) on top, {remaining.Count} on bottom.");
    }
}

/// <summary>甄姬·洛神：准备阶段你可以进行判定，若结果为黑色，你获得此牌并可以继续判定。</summary>
public sealed class LuoshenSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.PreparePhase];

    public override string Name => "洛神";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner);

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var keepJudging = await engine.AskYesNoAsync(
            owner,
            "洛神：是否进行一次判定？若为黑色，你可以获得判定牌并继续判定。",
            cancellationToken);
        while (keepJudging && owner.Alive && engine.State.Winner == GameWinner.None)
        {
            var judgment = await engine.JudgeAsync(owner, cancellationToken, "洛神");
            var effectiveSuit = engine.GetEffectiveSuit(owner, judgment.Suit);
            if (effectiveSuit.Color() == CardColor.Black)
            {
                if (engine.State.ProcessingArea.Remove(judgment.CardId))
                {
                    owner.Hand.Add(judgment.CardId);
                }

                engine.State.Log.Add(
                    $"Player {owner.Id} uses [洛神] and obtains black judgment card {judgment.CardId}.");
                keepJudging = await engine.AskYesNoAsync(
                    owner,
                    "洛神：判定为黑色，是否继续判定？",
                    cancellationToken);
            }
            else
            {
                engine.DiscardJudgmentCardFromProcessing(owner, judgment.CardId);
                engine.State.Log.Add($"Player {owner.Id}'s [洛神] judgment is red; the skill stops.");
                break;
            }
        }
    }
}
