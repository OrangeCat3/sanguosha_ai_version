using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>
/// Base class for play-phase active skills (出牌阶段主动技) that present a <see cref="PlayOption"/>
/// and execute by composing atomic <see cref="Actions.GameAction"/> primitives.
/// </summary>
public abstract class ActiveSkill : Skill
{
    /// <summary>Identifier carried in <see cref="PlayOption.SkillId"/>; defaults to <see cref="Skill.Name"/>.</summary>
    public virtual string SkillId => Name;

    /// <summary>Returns <c>true</c> if <paramref name="owner"/> may currently activate this skill in the play phase.</summary>
    public abstract bool CanUse(GameEngine engine, PlayerState owner);

    /// <summary>User-facing description shown on the play-phase action button.</summary>
    public abstract string GetPlayOptionLabel(GameEngine engine, PlayerState owner);

    /// <summary>Builds the <see cref="PlayOption"/> offered during the play phase.</summary>
    public virtual PlayOption CreatePlayOption(GameEngine engine, PlayerState owner) =>
        new()
        {
            Id = $"skill:{SkillId}",
            Kind = PlayOptionKind.UseSkill,
            SkillId = SkillId,
            Label = GetPlayOptionLabel(engine, owner),
        };

    /// <summary>
    /// Adds all play-phase options offered by this skill for <paramref name="owner"/>.
    /// Defaults to adding <see cref="CreatePlayOption"/> when <see cref="CanUse"/> is true.
    /// </summary>
    public virtual void AddPlayOptions(GameEngine engine, List<PlayOption> options, PlayerState owner)
    {
        if (CanUse(engine, owner))
        {
            options.Add(CreatePlayOption(engine, owner));
        }
    }

    /// <summary>
    /// Adds play-phase options that this skill (owned by <paramref name="owner"/>) grants to another
    /// player <paramref name="actor"/> during <paramref name="actor"/>'s play phase (e.g. lord skills
    /// such as 黄天 and 制霸).
    /// </summary>
    public virtual void AddPlayOptionsForOtherPlayer(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner,
        PlayerState actor)
    {
    }

    /// <summary>
    /// Returns <c>true</c> if this active skill handles the chosen <paramref name="option"/>.
    /// Defaults to matching <see cref="PlayOption.SkillId"/> against <see cref="SkillId"/>.
    /// </summary>
    public virtual bool HandlesPlayOption(PlayOption option) =>
        string.Equals(option.SkillId, SkillId, StringComparison.Ordinal);

    /// <summary>Executes the active skill effect via engine queries and atomic actions.</summary>
    public abstract Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken);

    /// <summary>
    /// Executes the active skill for the chosen <paramref name="option"/>.
    /// Defaults to calling <see cref="ExecuteAsync(GameEngine, PlayerState, CancellationToken)"/>.
    /// </summary>
    public virtual Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        PlayOption option,
        CancellationToken cancellationToken) =>
        ExecuteAsync(engine, owner, cancellationToken);
}
