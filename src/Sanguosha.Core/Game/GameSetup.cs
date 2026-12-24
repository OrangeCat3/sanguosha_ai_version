using Sanguosha.Core.Cards;

namespace Sanguosha.Core.Game;

public sealed record PlayerSetup(string Name, string GeneralId);

/// <summary>Inputs for creating a fresh match.</summary>
public sealed class GameSetup
{
    /// <summary>Seat order: index 0 sits first, and so on. A player's id equals the seat index.</summary>
    public required IReadOnlyList<PlayerSetup> Players { get; init; }

    /// <summary>The full physical card list. Shuffling and dealing happen inside the engine.</summary>
    public required IReadOnlyList<CardInstance> Deck { get; init; }

    public int Seed { get; init; }
    public GameMode Mode { get; init; } = GameMode.Junzheng;
    public int InitialHandSize { get; init; } = 4;

    /// <summary>Set false in deterministic scenario tests to keep the supplied deck order.</summary>
    public bool ShuffleDeck { get; init; } = true;

    /// <summary>Number of pre-match luck card (手气卡) redraw chances offered to each player. Defaults to 0 so deterministic scenario tests are unaffected; UI matches pass 3.</summary>
    public int LuckCardCount { get; init; } = 0;

    /// <summary>Optional fixed seat-order identities (tests). Normally left null and dealt randomly.</summary>
    public IReadOnlyList<Identity>? FixedIdentities { get; init; }
}
