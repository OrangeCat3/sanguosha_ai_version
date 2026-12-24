using System.Collections.Concurrent;
using Sanguosha.Core.Ai.Modes;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Ai;

/// <summary>
/// 游戏模式行为树注册表：根据 <see cref="GameMode"/> 返回对应模式的独立行为树套件。
/// </summary>
public static class BotBehaviorProfileRegistry
{
    private static readonly ConcurrentDictionary<GameMode, IBotBehaviorProfile> Profiles = new(
        new Dictionary<GameMode, IBotBehaviorProfile>
        {
            [GameMode.Junzheng] = new JunzhengBehaviorProfile(),
            [GameMode.Guozhan] = new GuozhanBehaviorProfile(),
        });

    public static IReadOnlyCollection<GameMode> RegisteredModes => Profiles.Keys.ToArray();

    public static IBotBehaviorProfile Get(GameMode mode)
    {
        if (Profiles.TryGetValue(mode, out var profile))
        {
            return profile;
        }

        throw new KeyNotFoundException($"No AI behavior profile registered for game mode '{mode}'.");
    }

    public static bool TryGet(GameMode mode, out IBotBehaviorProfile? profile) =>
        Profiles.TryGetValue(mode, out profile);

    public static void Register(IBotBehaviorProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        Profiles[profile.Mode] = profile;
    }
}
