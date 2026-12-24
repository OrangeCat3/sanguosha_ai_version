namespace Sanguosha.Core.Cards;

public enum Suit
{
    Spade,
    Heart,
    Club,
    Diamond,
}

public enum CardColor
{
    Red,
    Black,
}

public static class SuitExtensions
{
    public static CardColor Color(this Suit suit) =>
        suit is Suit.Heart or Suit.Diamond ? CardColor.Red : CardColor.Black;
}

public enum CardCategory
{
    Basic,
    Trick,
    DelayedTrick,
    Equipment,
}

public enum EquipSlot
{
    Weapon,
    Armor,
    OffensiveHorse,
    DefensiveHorse,
    Treasure,
}

/// <summary>Static definition of a kind of card (not a physical copy).</summary>
public sealed record CardDefinition(
    string Id,
    string Name,
    CardCategory Category,
    EquipSlot? EquipSlot = null,
    int WeaponRange = 0);

/// <summary>A physical card: definition + suit + rank. Id is unique within a match.</summary>
public sealed record CardInstance(int Id, string DefinitionId, Suit Suit, int Rank)
{
    public CardColor Color => Suit.Color();
}
