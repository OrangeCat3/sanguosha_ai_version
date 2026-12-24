namespace Sanguosha.Core.Game;

/// <summary>SplitMix64 PRNG. Stable across runtimes so replays stay deterministic.</summary>
public sealed class GameRandom
{
    private ulong _state;

    public GameRandom(int seed)
    {
        _state = unchecked((ulong)(uint)seed);
    }

    private GameRandom(ulong state)
    {
        _state = state;
    }

    public GameRandom Clone() => new(_state);

    public ulong NextUInt64()
    {
        unchecked
        {
            _state += 0x9E3779B97F4A7C15UL;
            var z = _state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    /// <summary>Returns an integer in [0, maxExclusive).</summary>
    public int NextInt(int maxExclusive)
    {
        if (maxExclusive <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxExclusive), "must be positive");
        }

        return (int)(NextUInt64() % (ulong)maxExclusive);
    }

    /// <summary>Fisher–Yates shuffle.</summary>
    public void Shuffle<T>(IList<T> items)
    {
        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = NextInt(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }
}
