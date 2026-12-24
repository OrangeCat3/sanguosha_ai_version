namespace Sanguosha.Core.Decisions;

/// <summary>
/// A player's decision provider: scripted tests, local Godot UI, remote network seat or bot.
/// The implementation must answer the exact request it received.
/// </summary>
public interface IPlayerAgent
{
    ValueTask<PlayerDecision> DecideAsync(DecisionRequest request, CancellationToken cancellationToken = default);
}
