using Sanguosha.Core.Cards;
using System.Text.Json.Serialization;

namespace Sanguosha.Core.Decisions;

/// <summary>A question the rules engine asks one player. The answer must stay within this request.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$kind")]
[JsonDerivedType(typeof(ChooseCardsRequest), "choose_cards")]
[JsonDerivedType(typeof(ChooseOptionRequest), "choose_option")]
[JsonDerivedType(typeof(PlayPhaseRequest), "play_phase")]
[JsonDerivedType(typeof(ChooseTargetCardRequest), "choose_target_card")]
public abstract record DecisionRequest
{
    public required int PlayerId { get; init; }
    public required string Prompt { get; init; }
}

/// <summary>Choose some cards from a candidate set (discard, play a 闪, etc.).</summary>
public sealed record ChooseCardsRequest : DecisionRequest
{
    public required IReadOnlyList<int> CandidateCardIds { get; init; }
    public int MinCount { get; init; } = 1;
    public int MaxCount { get; init; } = 1;
    public bool AllowCancel { get; init; }
}

public sealed record DecisionOption(string Id, string Label);

/// <summary>Choose one option (optional skill, yes/no, etc.).</summary>
public sealed record ChooseOptionRequest : DecisionRequest
{
    public required IReadOnlyList<DecisionOption> Options { get; init; }
    public bool AllowCancel { get; init; } = true;
}

public enum PlayOptionKind
{
    UseCard,
    UseSkill,
    EndPhase,
}

/// <summary>One legal play-phase action offered to the active player.</summary>
public sealed record PlayOption
{
    public required string Id { get; init; }
    public required PlayOptionKind Kind { get; init; }
    public int? CardId { get; init; }
    public IReadOnlyList<int> TargetIds { get; init; } = Array.Empty<int>();
    /// <summary>Extra physical cards used for a virtual card (e.g. 丈八蛇矛 uses two hand cards as one 杀).</summary>
    public IReadOnlyList<int> ExtraCardIds { get; init; } = Array.Empty<int>();
    /// <summary>Optional play variant such as "fire" (朱雀羽扇) or "zhangba" (丈八蛇矛).</summary>
    public string? Variant { get; init; }
    public string? SkillId { get; init; }
    public required string Label { get; init; }
    public string? CardName { get; init; }
}

/// <summary>A play-phase decision: choose one of the enumerated legal options, including ending the phase.</summary>
public sealed record PlayPhaseRequest : DecisionRequest
{
    public required IReadOnlyList<PlayOption> Options { get; init; }
}

public enum TargetCardZone
{
    Hand,
    Equipment,
    Judgment,
}

/// <summary>
/// One selectable card in another player's zones. Hand card identities stay null so the chooser
/// only picks a position; equipment and judgment cards are public.
/// </summary>
public sealed record TargetCardOption
{
    public required string Id { get; init; }
    public required TargetCardZone Zone { get; init; }
    public int Index { get; init; }
    public EquipSlot? EquipSlot { get; init; }
    public int? CardId { get; init; }
    public required string Label { get; init; }
}

/// <summary>Choose one card from another player's hand / equipment / judgment zones.</summary>
public sealed record ChooseTargetCardRequest : DecisionRequest
{
    public required int TargetPlayerId { get; init; }
    public required IReadOnlyList<TargetCardOption> Options { get; init; }
}

/// <summary>Raw answer supplied by an <see cref="IPlayerAgent"/>.</summary>
public sealed record PlayerDecision
{
    public IReadOnlyList<int> CardIds { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> PlayerIds { get; init; } = Array.Empty<int>();
    public string? OptionId { get; init; }
    public bool Canceled { get; init; }

    public static PlayerDecision Cards(params int[] cardIds) => new() { CardIds = cardIds };
    public static PlayerDecision Players(params int[] playerIds) => new() { PlayerIds = playerIds };
    public static PlayerDecision Option(string optionId) => new() { OptionId = optionId };
    public static PlayerDecision Cancel() => new() { Canceled = true };
}
