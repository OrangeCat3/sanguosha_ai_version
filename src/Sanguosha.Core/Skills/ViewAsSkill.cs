using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>
/// Base class for single-card view-as / conversion skills (牌面转化技), covering both
/// play-phase card conversions (e.g. 武圣/奇袭/国色/火计/连环/断粮/酒池/龙魂)
/// and out-of-turn response conversions (e.g. 倾国/龙胆/急救/看破/龙魂).
/// </summary>
public abstract class ViewAsSkill : Skill
{
    /// <summary>Variant key written into <see cref="PlayOption.Variant"/> (e.g. "wusheng", "qixi").</summary>
    public virtual string Variant => Name;

    /// <summary>
    /// Appends play-phase converted <see cref="PlayOption"/> entries for <paramref name="cardId"/>
    /// when <paramref name="owner"/> can convert <paramref name="physicalCard"/> via this skill.
    /// </summary>
    public virtual void AddPlayPhaseOptions(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition definition)
    {
    }

    /// <summary>
    /// Validates and returns the virtual <see cref="CardDefinition"/> for a play-phase option
    /// carrying this skill's <see cref="Variant"/>, or <c>null</c> if the conversion is invalid.
    /// </summary>
    public virtual CardDefinition? ResolvePlayPhaseConversion(
        GameEngine engine,
        PlayerState owner,
        int cardId,
        CardInstance physicalCard,
        CardDefinition originalDefinition) => null;

    /// <summary>
    /// Returns <c>true</c> if <paramref name="owner"/> may play or use <paramref name="physicalCard"/>
    /// as a response card matching <paramref name="responseCardId"/> ("sha", "shan", "tao", "wuxie").
    /// </summary>
    public virtual bool CanConvertForResponse(
        GameEngine engine,
        PlayerState owner,
        CardInstance physicalCard,
        string responseCardId) => false;

    /// <summary>
    /// Whether <paramref name="physicalCard"/> used as a 【杀】 by <paramref name="owner"/> ignores attack range
    /// (e.g. 武神: 红桃【杀】无距离限制).
    /// </summary>
    public virtual bool IgnoresSlashDistance(
        GameState state,
        PlayerState owner,
        CardInstance physicalCard) => false;

    /// <summary>
    /// Appends multi-card play-phase converted <see cref="PlayOption"/> entries (e.g. 乱击).
    /// Called once per play phase after single-card options.
    /// </summary>
    public virtual void AddMultiCardPlayPhaseOptions(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner)
    {
    }

    /// <summary>
    /// Executes a multi-card play-phase conversion option carrying this skill's <see cref="Variant"/>.
    /// Returns <c>true</c> if this skill handled execution; <c>false</c> to fall through to single-card resolution.
    /// </summary>
    public virtual Task<bool> TryExecuteMultiCardPlayAsync(
        GameEngine engine,
        PlayerState owner,
        PlayOption option,
        CancellationToken cancellationToken) =>
        Task.FromResult(false);
}
