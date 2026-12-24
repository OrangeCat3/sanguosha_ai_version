using Sanguosha.Core.Cards;

namespace Sanguosha.Core.Game;

public enum GamePhase
{
    None,
    Prepare,
    Judgment,
    Draw,
    Play,
    Discard,
    Finish,
}

public enum GameWinner
{
    None,
    LordSide,
    RebelSide,
    Renegade,
}

public enum DamageNature
{
    Normal,
    Fire,
    Thunder,
}

/// <summary>Full authoritative state. Never send this object to clients as-is.</summary>
public sealed class GameState
{
    public required GameRandom Random { get; init; }
    public GameMode Mode { get; init; } = GameMode.Junzheng;
    public List<PlayerState> Players { get; } = [];
    public Dictionary<int, CardInstance> Cards { get; } = [];

    /// <summary>Index 0 is the top of the draw pile.</summary>
    public List<int> DrawPile { get; } = [];

    public List<int> DiscardPile { get; } = [];
    public List<int> ProcessingArea { get; } = [];

    public int CurrentPlayerId { get; set; }
    public int TurnNumber { get; set; }
    public int ShaUsesThisPlayPhase { get; set; }
    /// <summary>放权等技能产生的额外回合：当前角色回合结束后，由该角色立即行动。</summary>
    public int? PendingExtraTurnPlayerId { get; set; }
    /// <summary>当前正在进行判定（尚未最终生效）的判定牌 ID，供改判技与客户端展示。</summary>
    public int? PendingJudgmentCardId { get; set; }
    /// <summary>当前正在进行判定的角色 ID。</summary>
    public int? PendingJudgmentPlayerId { get; set; }
    /// <summary>当前正在进行的判定原因（如闪电、乐不思蜀、雷击、八卦阵、洛神等）。</summary>
    public string? PendingJudgmentReason { get; set; }
    public GamePhase Phase { get; set; } = GamePhase.None;
    public GameWinner Winner { get; set; } = GameWinner.None;
    public List<string> Log { get; } = [];

    public IEnumerable<PlayerState> AlivePlayers => Players.Where(p => p.Alive);
    public PlayerState CurrentPlayer => Player(CurrentPlayerId);
    public PlayerState Lord => Players.Single(p => p.Identity == Identity.Lord);

    public PlayerState Player(int id) => Players.First(p => p.Id == id);
    public CardInstance Card(int id) => Cards[id];
}
