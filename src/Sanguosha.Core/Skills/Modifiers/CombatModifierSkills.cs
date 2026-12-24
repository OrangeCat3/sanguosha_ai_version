using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Skills.Modifiers;

/// <summary>吕布·无双：锁定技，你使用的【杀】需两张【闪】抵消；与你【决斗】的角色每次需打出两张【杀】。</summary>
public sealed class WushuangSkill : RuleModifierSkill
{
    public override string Name => "无双";

    public override int GetRequiredJinksForSlash(
        GameState state,
        PlayerState owner,
        PlayerState source,
        PlayerState target) =>
        ReferenceEquals(owner, source) ? 2 : 1;

    public override int GetRequiredSlashesForDuel(
        GameState state,
        PlayerState owner,
        PlayerState opponent,
        PlayerState responder) =>
        ReferenceEquals(owner, opponent) ? 2 : 1;
}

/// <summary>董卓·肉林：锁定技，你对女性角色使用的【杀】、或女性角色对你使用的【杀】，均需两张【闪】抵消。</summary>
public sealed class RoulinSkill : RuleModifierSkill
{
    public override string Name => "肉林";

    public override int GetRequiredJinksForSlash(
        GameState state,
        PlayerState owner,
        PlayerState source,
        PlayerState target)
    {
        if (ReferenceEquals(owner, source) && GeneralCatalog.IsFemale(target.GeneralId))
        {
            return 2;
        }

        if (ReferenceEquals(owner, target) && GeneralCatalog.IsFemale(source.GeneralId))
        {
            return 2;
        }

        return 1;
    }
}

/// <summary>孟获·祸首：锁定技，【南蛮入侵】对你无效；其他角色使用的【南蛮入侵】结算后，你获得之。</summary>
public sealed class HuoshouSkill : RuleModifierSkill
{
    private static readonly GameEventType[] Events = [GameEventType.NanmanResolved];

    public override string Name => "祸首";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool IsImmuneToAoe(GameState state, PlayerState owner, string aoeDefinitionId) =>
        aoeDefinitionId == "nanman";

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        gameEvent.CardId is { } cardId &&
        gameEvent.Source?.Id != owner.Id &&
        engine.State.ProcessingArea.Contains(cardId);

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (gameEvent.CardId is { } cardId && engine.State.ProcessingArea.Remove(cardId))
        {
            owner.Hand.Add(cardId);
            engine.State.Log.Add(
                $"Player {owner.Id} obtains the [南蛮入侵] after resolution via 祸首/巨象.");
            gameEvent.Cancel = true;
        }

        return Task.CompletedTask;
    }
}

/// <summary>祝融·巨象：锁定技，【南蛮入侵】对你无效；其他角色使用的【南蛮入侵】结算后，你获得之。</summary>
public sealed class JuxiangSkill : RuleModifierSkill
{
    private static readonly GameEventType[] Events = [GameEventType.NanmanResolved];

    public override string Name => "巨象";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool IsImmuneToAoe(GameState state, PlayerState owner, string aoeDefinitionId) =>
        aoeDefinitionId == "nanman";

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        gameEvent.CardId is { } cardId &&
        gameEvent.Source?.Id != owner.Id &&
        engine.State.ProcessingArea.Contains(cardId);

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (gameEvent.CardId is { } cardId && engine.State.ProcessingArea.Remove(cardId))
        {
            owner.Hand.Add(cardId);
            engine.State.Log.Add(
                $"Player {owner.Id} obtains the [南蛮入侵] after resolution via 祸首/巨象.");
            gameEvent.Cancel = true;
        }

        return Task.CompletedTask;
    }
}
