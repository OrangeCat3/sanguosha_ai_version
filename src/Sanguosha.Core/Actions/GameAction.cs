using Sanguosha.Core.Game;

namespace Sanguosha.Core.Actions;

/// <summary>
/// Base class for all atomic game primitives (card movement, damage, HP loss, recovery, judgment,
/// flip/chain, marks, death). Skills never mutate <see cref="PlayerState"/> directly for these
/// operations; instead they compose or intercept <see cref="GameAction"/> instances via
/// <see cref="GameEngine.ExecuteAsync(GameAction, CancellationToken)"/>.
/// </summary>
public abstract class GameAction
{
    /// <summary>Human-readable action identifier for logs and diagnostics.</summary>
    public abstract string ActionName { get; }

    /// <summary>Set to <c>true</c> if a <c>Before*</c> trigger canceled this action before execution.</summary>
    public bool Canceled { get; internal set; }

    internal abstract Task ExecuteCoreAsync(GameEngine engine, CancellationToken cancellationToken);
}

/// <summary>Typed atomic action that yields a structured result upon completion.</summary>
public abstract class GameAction<TResult> : GameAction
{
    /// <summary>Result produced when the action completes (default when canceled).</summary>
    public TResult Result { get; internal set; } = default!;
}
