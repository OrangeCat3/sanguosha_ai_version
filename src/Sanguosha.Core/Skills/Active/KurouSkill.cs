using Sanguosha.Core.Actions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Active;

/// <summary>黄盖·苦肉：出牌阶段，你可以失去 1 点体力，然后摸两张牌。</summary>
public sealed class KurouSkill : ActiveSkill
{
    public override string Name => "苦肉";

    public override bool CanUse(GameEngine engine, PlayerState owner) => owner.Alive;

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "苦肉：失去 1 点体力，然后摸两张牌";

    public override async Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken)
    {
        engine.State.Log.Add($"Player {owner.Id} uses [苦肉], loses 1 HP and draws 2 cards.");
        await engine.ExecuteAsync(new LoseHpAction(owner.Id, 1), cancellationToken);
        if (owner.Alive)
        {
            await engine.ExecuteAsync(new DrawCardsAction(owner.Id, 2, owner.Id), cancellationToken);
        }
    }
}
