namespace Sanguosha.Core.Actions;

/// <summary>Logical card zones in the game state.</summary>
public enum CardZone
{
    DrawPile,
    DiscardPile,
    ProcessingArea,
    Hand,
    Equipment,
    JudgmentArea,
    StarCards,
    BuquCards,
    TianCards,
    MuniuCards,
}

/// <summary>Semantic reason for a card movement, exposed to Before/AfterCardsMoved triggers.</summary>
public enum CardMoveReason
{
    Unknown,
    Draw,
    Discard,
    Use,
    Play,
    Give,
    Steal,
    Equip,
    Judge,
    Reveal,
    SpecialZone,
    Death,
}

/// <summary>Named player/general marks modified via <see cref="ChangeMarkAction"/>.</summary>
public enum MarkKind
{
    /// <summary>神司马懿·忍戒“忍”标记。</summary>
    Ren,

    /// <summary>神吕布·狂暴“暴怒”标记。</summary>
    Rage,

    /// <summary>神关羽·武魂“梦魇”标记（挂在目标角色上）。</summary>
    Mengyan,

    /// <summary>神诸葛亮·狂风标记（挂在目标角色上）。</summary>
    Kuangfeng,

    /// <summary>神诸葛亮·大雾标记（挂在目标角色上）。</summary>
    Dawu,
}
