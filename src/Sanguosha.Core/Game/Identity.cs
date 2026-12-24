namespace Sanguosha.Core.Game;

public enum Identity
{
    Lord,
    Loyalist,
    Rebel,
    Renegade,
}

/// <summary>Standard identity mode seat distributions.</summary>
public static class IdentityDealer
{
    private static readonly IReadOnlyDictionary<int, Identity[]> Templates =
        new Dictionary<int, Identity[]>
        {
            [5] = [Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Rebel, Identity.Renegade],
            [8] =
            [
                Identity.Lord,
                Identity.Loyalist,
                Identity.Loyalist,
                Identity.Rebel,
                Identity.Rebel,
                Identity.Rebel,
                Identity.Rebel,
                Identity.Renegade,
            ],
        };

    public static IReadOnlyCollection<int> SupportedPlayerCounts => (IReadOnlyCollection<int>)Templates.Keys;

    public static bool IsSupported(int playerCount) => Templates.ContainsKey(playerCount);

    /// <summary>Returns identities in seat order, already shuffled.</summary>
    public static Identity[] Deal(int playerCount, GameRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (!Templates.TryGetValue(playerCount, out var template))
        {
            throw new NotSupportedException(
                $"Identity mode with {playerCount} players is not supported yet. " +
                $"Supported: {string.Join(", ", Templates.Keys)}.");
        }

        var roles = template.ToArray();
        random.Shuffle(roles);
        return roles;
    }
}
