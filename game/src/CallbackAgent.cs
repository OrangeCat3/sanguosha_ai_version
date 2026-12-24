using System;
using System.Threading;
using System.Threading.Tasks;
using Sanguosha.Core.Decisions;

namespace Sanguosha.Game;

/// <summary>Bridges the engine's IPlayerAgent calls to the Godot UI (for the local human player).</summary>
public sealed class CallbackAgent : IPlayerAgent
{
    private readonly Func<DecisionRequest, ValueTask<PlayerDecision>> _callback;

    public CallbackAgent(Func<DecisionRequest, ValueTask<PlayerDecision>> callback)
    {
        _callback = callback;
    }

    public ValueTask<PlayerDecision> DecideAsync(
        DecisionRequest request,
        CancellationToken cancellationToken = default) => _callback(request);
}
