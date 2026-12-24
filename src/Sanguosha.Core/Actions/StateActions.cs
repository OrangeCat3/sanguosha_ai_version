using Sanguosha.Core.Game;

namespace Sanguosha.Core.Actions;

/// <summary>
/// Reveals the top card of the draw pile as a judgment card, fires <see cref="GameEventType.Judging"/>
/// for replacement skills (鬼才/鬼道/极略), and fires <see cref="GameEventType.JudgeFinished"/>.
/// The revealed card remains in <see cref="GameState.ProcessingArea"/> until the caller disposes it.
/// </summary>
public sealed class JudgeAction : GameAction<JudgmentResult>
{
    public JudgeAction(int subjectId, string? reason = null)
    {
        SubjectId = subjectId;
        Reason = reason;
    }

    public override string ActionName => "Judge";

    public int SubjectId { get; }

    /// <summary>Optional human-readable judgment cause (e.g. "闪电", "乐不思蜀", "雷击", "八卦阵", "洛神").</summary>
    public string? Reason { get; }

    internal override async Task ExecuteCoreAsync(GameEngine engine, CancellationToken cancellationToken)
    {
        Result = await engine.ExecuteJudgeActionAsync(this, cancellationToken);
    }
}

/// <summary>
/// Flips a player's general card face-down or face-up (翻面), firing <see cref="GameEventType.AfterTurnOver"/>.
/// Returns <c>true</c> if the player is now face-down, <c>false</c> if face-up.
/// </summary>
public sealed class TurnOverAction : GameAction<bool>
{
    public TurnOverAction(int targetId, int? sourceId = null)
    {
        TargetId = targetId;
        SourceId = sourceId;
    }

    public override string ActionName => "TurnOver";

    public int TargetId { get; }

    public int? SourceId { get; }

    internal override async Task ExecuteCoreAsync(GameEngine engine, CancellationToken cancellationToken)
    {
        Result = await engine.ExecuteTurnOverActionAsync(this, cancellationToken);
    }
}

/// <summary>
/// Sets or toggles a player's iron-chain state (横置/重置), firing <see cref="GameEventType.AfterChainChanged"/>.
/// Returns the resulting <see cref="PlayerState.IsChained"/> state.
/// </summary>
public sealed class ChainAction : GameAction<bool>
{
    public ChainAction(int targetId, bool? targetState = null, int? sourceId = null)
    {
        TargetId = targetId;
        TargetState = targetState;
        SourceId = sourceId;
    }

    public override string ActionName => "Chain";

    public int TargetId { get; }

    /// <summary>Explicit target chain state, or <c>null</c> to toggle.</summary>
    public bool? TargetState { get; }

    public int? SourceId { get; }

    internal override async Task ExecuteCoreAsync(GameEngine engine, CancellationToken cancellationToken)
    {
        Result = await engine.ExecuteChainActionAsync(this, cancellationToken);
    }
}

/// <summary>
/// Modifies a named general mark (忍/暴怒/梦魇/狂风/大雾) and fires <see cref="GameEventType.AfterMarkChanged"/>.
/// Returns the resulting mark count (or 1/0 for boolean target marks such as 狂风/大雾).
/// </summary>
public sealed class ChangeMarkAction : GameAction<int>
{
    public ChangeMarkAction(
        int ownerId,
        MarkKind mark,
        int delta,
        int? targetPlayerId = null,
        string? reason = null)
    {
        OwnerId = ownerId;
        Mark = mark;
        Delta = delta;
        TargetPlayerId = targetPlayerId;
        Reason = reason;
    }

    public override string ActionName => "ChangeMark";

    public int OwnerId { get; }

    public MarkKind Mark { get; }

    public int Delta { get; }

    /// <summary>Target player id for cross-player marks (梦魇/狂风/大雾).</summary>
    public int? TargetPlayerId { get; }

    public string? Reason { get; }

    internal override async Task ExecuteCoreAsync(GameEngine engine, CancellationToken cancellationToken)
    {
        Result = await engine.ExecuteChangeMarkActionAsync(this, cancellationToken);
    }
}

/// <summary>
/// Executes player death: <see cref="GameEventType.BeforeDeath"/>, identity reveal,
/// <see cref="GameEventType.Death"/>, zone cleanup, kill rewards/penalties, and victory check.
/// </summary>
public sealed class KillPlayerAction : GameAction
{
    public KillPlayerAction(int victimId, int? killerId = null)
    {
        VictimId = victimId;
        KillerId = killerId;
    }

    public override string ActionName => "KillPlayer";

    public int VictimId { get; }

    public int? KillerId { get; }

    internal override Task ExecuteCoreAsync(GameEngine engine, CancellationToken cancellationToken) =>
        engine.ExecuteKillPlayerActionAsync(this, cancellationToken);
}
