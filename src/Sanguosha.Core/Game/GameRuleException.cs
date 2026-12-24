namespace Sanguosha.Core.Game;

public class GameRuleException : Exception
{
    public GameRuleException(string message) : base(message)
    {
    }
}

/// <summary>An agent answered outside the allowed choices.</summary>
public sealed class InvalidDecisionException : GameRuleException
{
    public InvalidDecisionException(int playerId, string message) : base(message)
    {
        PlayerId = playerId;
    }

    public int PlayerId { get; }
}
