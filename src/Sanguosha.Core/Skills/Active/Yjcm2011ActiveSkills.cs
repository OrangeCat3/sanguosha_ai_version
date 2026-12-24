using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Active;

/// <summary>曹植·酒诗：正面朝上时翻面视为使用【酒】（含濒死自救）；背面朝上受到伤害后可翻回正面。</summary>
public sealed class JiushiSkill : ActiveSkill
{
    private static readonly GameEventType[] Events =
    [
        GameEventType.Damaged,
        GameEventType.Dying,
    ];

    public override string Name => "酒诗";
    public override int Priority => 5;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent)
    {
        if (!ReferenceEquals(gameEvent.Target, owner))
        {
            return false;
        }

        return gameEvent.Type == GameEventType.Dying
            ? owner.Hp <= 0 && !owner.Flags.Contains("翻面")
            : owner.Flags.Contains("翻面");
    }

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (gameEvent.Type == GameEventType.Dying)
        {
            if (await engine.TryJiushiDyingSaveAsync(owner, cancellationToken))
            {
                gameEvent.Cancel = true;
            }

            return;
        }

        await engine.TryJiushiFlipBackAsync(owner, cancellationToken);
    }

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.Flags.Contains("翻面") && !owner.UsedJiuThisTurn;

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "酒诗：将武将牌翻面，视为使用一张【酒】";

    public override async Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!owner.Skills.Contains(Name) || owner.Flags.Contains("翻面") || owner.UsedJiuThisTurn)
        {
            return;
        }

        await engine.ExecuteAsync(new TurnOverAction(owner.Id), cancellationToken);
        owner.UsedJiuThisTurn = true;
        owner.SlashDamageBonus += 1;
        engine.State.Log.Add($"Player {owner.Id} uses [酒诗], flips face down, and gains [酒] (+1 杀 damage).");
    }
}

/// <summary>马谡·心战：出牌阶段限一次，手牌数大于体力上限时观看牌堆顶三张牌，获得其中任意张红桃牌。</summary>
public sealed class XinzhanSkill : ActiveSkill
{
    public override string Name => "心战";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) && owner.Hand.Count > owner.MaxHp;

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "心战：观看牌堆顶三张牌，获得其中任意张红桃牌";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteXinzhanAsync(owner, cancellationToken);
}

/// <summary>法正·眩惑：出牌阶段限一次，交一张红桃手牌给其他角色，并夺取其一张牌分配。</summary>
public sealed class XuanhuoSkill : ActiveSkill
{
    public override string Name => "眩惑";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        owner.Hand.Any(cardId => engine.State.Card(cardId).Suit == Suit.Heart) &&
        engine.State.AlivePlayers.Any(candidate => candidate.Id != owner.Id);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "眩惑：交一张红桃手牌给其他角色，并夺取其一张牌分配";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteXuanhuoAsync(owner, cancellationToken);
}

/// <summary>吴国太·甘露：出牌阶段限一次，交换两名装备数差不超过已损失体力值的角色的装备区。</summary>
public sealed class GanluSkill : ActiveSkill
{
    public override string Name => "甘露";

    public override bool CanUse(GameEngine engine, PlayerState owner)
    {
        if (owner.UsedSkillsThisTurn.Contains(Name))
        {
            return false;
        }

        var maxDiff = Math.Max(0, owner.MaxHp - owner.Hp);
        var alive = engine.State.AlivePlayers.ToArray();
        return alive.Any(first => alive.Any(second =>
            second.Id != first.Id &&
            (first.Equipment.Count > 0 || second.Equipment.Count > 0) &&
            Math.Abs(first.Equipment.Count - second.Equipment.Count) <= maxDiff));
    }

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner)
    {
        var maxDiff = Math.Max(0, owner.MaxHp - owner.Hp);
        return $"甘露：交换两名装备数差不超过 {maxDiff} 的角色的装备区";
    }

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteGanluAsync(owner, cancellationToken);
}

/// <summary>高顺·陷阵：出牌阶段限一次，与一名角色拼点，赢则本回合无视其防具且对其出杀无限制。</summary>
public sealed class XianzhenSkill : ActiveSkill
{
    public override string Name => "陷阵";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        owner.Hand.Count > 0 &&
        engine.State.AlivePlayers.Any(candidate => candidate.Id != owner.Id && candidate.Hand.Count > 0);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "陷阵：与一名角色拼点，赢则本回合无视其防具且对其出杀无限制";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteXianzhenAsync(owner, cancellationToken);
}

/// <summary>陈宫·明策：出牌阶段限一次，将一张杀或装备牌交给其他角色，令其视为出杀或摸牌。</summary>
public sealed class MingceSkill : ActiveSkill
{
    public override string Name => "明策";

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        !owner.UsedSkillsThisTurn.Contains(Name) &&
        (owner.Equipment.Count > 0 || owner.Hand.Any(cardId =>
        {
            var def = CardCatalog.Get(engine.State.Card(cardId).DefinitionId);
            return GameEngine.IsSlashDefinition(def.Id) || def.Category == CardCategory.Equipment;
        })) &&
        engine.State.AlivePlayers.Any(candidate => candidate.Id != owner.Id);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "明策：将一张杀或装备牌交给其他角色，令其视为出杀或摸牌";

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        engine.ExecuteMingceAsync(owner, cancellationToken);
}
