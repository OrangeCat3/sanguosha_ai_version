using Sanguosha.Core.Cards;
using Sanguosha.Core.Skills;

namespace Sanguosha.Core.Game;

/// <summary>Seat distance, horse modifiers and weapon attack range.</summary>
public static class DistanceCalculator
{
    /// <summary>Distance counting only living players, before horse modifiers.</summary>
    public static int SeatDistance(GameState state, int fromId, int toId)
    {
        if (fromId == toId)
        {
            return 0;
        }

        var alive = state.AlivePlayers.OrderBy(player => player.Seat).ToList();
        var fromIndex = alive.FindIndex(player => player.Id == fromId);
        var toIndex = alive.FindIndex(player => player.Id == toId);
        if (fromIndex < 0 || toIndex < 0)
        {
            throw new GameRuleException($"Cannot measure distance between player {fromId} and player {toId}: both must be alive.");
        }

        var clockwise = (toIndex - fromIndex + alive.Count) % alive.Count;
        return Math.Min(clockwise, alive.Count - clockwise);
    }

    /// <summary>Effective distance: seat distance, -1 for an offensive horse of the source, +1 for a defensive horse of the target.</summary>
    public static int Distance(GameState state, int fromId, int toId)
    {
        if (fromId == toId)
        {
            return 0;
        }

        var distance = SeatDistance(state, fromId, toId);
        var from = state.Player(fromId);
        var to = state.Player(toId);
        if (from.Equipment.ContainsKey(EquipSlot.OffensiveHorse))
        {
            distance--;
        }

        if (to.Equipment.ContainsKey(EquipSlot.DefensiveHorse))
        {
            distance++;
        }

        foreach (var modifier in SkillRegistry.GetRuleModifiers(to))
        {
            distance += modifier.GetDistanceToModifier(state, to, from);
        }

        foreach (var modifier in SkillRegistry.GetRuleModifiers(from))
        {
            distance += modifier.GetDistanceFromModifier(state, from, to);
        }

        return Math.Max(1, distance);
    }

    /// <summary>Attack range comes from the equipped weapon (default 1) plus any <see cref="RuleModifierSkill"/> bonuses.</summary>
    public static int AttackRange(GameState state, int playerId)
    {
        var player = state.Player(playerId);
        var range = 1;
        if (player.Equipment.TryGetValue(EquipSlot.Weapon, out var weaponCardId))
        {
            var definition = CardCatalog.Get(state.Card(weaponCardId).DefinitionId);
            range = Math.Max(1, definition.WeaponRange);
        }

        foreach (var modifier in SkillRegistry.GetRuleModifiers(player))
        {
            range += modifier.GetAttackRangeModifier(state, player);
        }

        return Math.Max(1, range);
    }
}
