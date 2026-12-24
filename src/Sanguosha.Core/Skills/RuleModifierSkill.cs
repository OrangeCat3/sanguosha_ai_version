using Sanguosha.Core.Cards;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>
/// Base class for passive rule-modifier skills (距离/攻击范围/手牌上限/出杀次数/锦囊距离/目标禁止).
/// Queried by <see cref="DistanceCalculator"/> and <see cref="GameEngine"/> without firing events.
/// </summary>
public abstract class RuleModifierSkill : Skill
{
    /// <summary>Delta applied when <paramref name="owner"/> calculates distance to <paramref name="target"/> (e.g. 马术 = -1).</summary>
    public virtual int GetDistanceFromModifier(GameState state, PlayerState owner, PlayerState target) => 0;

    /// <summary>Delta applied when <paramref name="source"/> calculates distance to <paramref name="owner"/> (e.g. 飞影 = +1).</summary>
    public virtual int GetDistanceToModifier(GameState state, PlayerState owner, PlayerState source) => 0;

    /// <summary>Delta applied to <paramref name="owner"/>'s attack range.</summary>
    public virtual int GetAttackRangeModifier(GameState state, PlayerState owner) => 0;

    /// <summary>Delta applied to <paramref name="owner"/>'s max hand cards in the discard phase (e.g. 绝境 = +2).</summary>
    public virtual int GetMaxHandCardsModifier(GameState state, PlayerState owner) => 0;

    /// <summary>Whether <paramref name="owner"/> ignores the once-per-play-phase 【杀】 limit (e.g. 咆哮).</summary>
    public virtual bool IgnoresSlashLimit(GameState state, PlayerState owner) => false;

    /// <summary>Whether <paramref name="owner"/> ignores distance restrictions when using tricks (e.g. 奇才).</summary>
    public virtual bool IgnoresTrickDistance(GameState state, PlayerState owner) => false;

    /// <summary>Whether <paramref name="owner"/> skips the discard phase entirely (e.g. 克己).</summary>
    public virtual bool SkipsDiscardPhase(GameState state, PlayerState owner) => false;

    /// <summary>
    /// Whether <paramref name="owner"/> cannot be chosen as a target of a card with
    /// <paramref name="cardDefinition"/> and optional <paramref name="cardSuit"/> (e.g. 空城/谦逊/帷幕).
    /// </summary>
    public virtual bool ProhibitsTarget(
        GameState state,
        PlayerState owner,
        PlayerState user,
        CardDefinition cardDefinition,
        Suit? cardSuit) => false;

    /// <summary>
    /// Number of 【闪】 required to dodge a 【杀】 between <paramref name="source"/> and <paramref name="target"/>
    /// (e.g. 无双/肉林 return 2). Queried on both source and target; the maximum is used.
    /// </summary>
    public virtual int GetRequiredJinksForSlash(
        GameState state,
        PlayerState owner,
        PlayerState source,
        PlayerState target) => 1;

    /// <summary>
    /// Number of 【杀】 required to answer a 【决斗】 when <paramref name="opponent"/> challenges
    /// <paramref name="responder"/> (e.g. 无双 returns 2). Queried on <paramref name="opponent"/>.
    /// </summary>
    public virtual int GetRequiredSlashesForDuel(
        GameState state,
        PlayerState owner,
        PlayerState opponent,
        PlayerState responder) => 1;

    /// <summary>Whether <paramref name="owner"/> is immune to the given AOE trick (e.g. 祸首/巨象 for 南蛮入侵).</summary>
    public virtual bool IsImmuneToAoe(GameState state, PlayerState owner, string aoeDefinitionId) => false;

    /// <summary>
    /// Overrides the effective suit of <paramref name="owner"/>'s cards or judgment cards (e.g. 红颜: 黑桃视为红桃).
    /// Return <c>null</c> to leave <paramref name="suit"/> unchanged.
    /// </summary>
    public virtual Suit? ModifySuit(GameState state, PlayerState owner, Suit suit) => null;

    /// <summary>
    /// Overrides the effective card definition ID for <paramref name="owner"/>'s <paramref name="card"/>
    /// (e.g. 禁酒: 【酒】视为【杀】). Return <c>null</c> to leave <paramref name="definitionId"/> unchanged.
    /// </summary>
    public virtual string? ModifyCardDefinitionId(
        GameState state,
        PlayerState owner,
        CardInstance card,
        string definitionId) => null;

    /// <summary>
    /// Virtual armor definition ID treated as equipped when <paramref name="owner"/> has no physical armor
    /// (e.g. 八阵 returns "bagua"). Return <c>null</c> if none.
    /// </summary>
    public virtual string? GetVirtualArmorDefinitionId(GameState state, PlayerState owner) => null;

    /// <summary>
    /// Whether <paramref name="owner"/> prohibits <paramref name="rescuer"/> from using 【桃】/【酒】
    /// to rescue <paramref name="dying"/> (e.g. 完杀).
    /// </summary>
    public virtual bool ProhibitsDyingRescue(
        GameState state,
        PlayerState owner,
        PlayerState dying,
        PlayerState rescuer) => false;
}
