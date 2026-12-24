using Sanguosha.Core.Cards;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Game;

public sealed class PlayerState
{
    public required int Id { get; init; }
    public required int Seat { get; init; }
    public required string Name { get; init; }
    public Identity Identity { get; set; }
    public bool IdentityRevealed { get; set; }
    public required string GeneralId { get; set; }
    public Kingdom Kingdom { get; set; }
    public int MaxHp { get; set; }
    public int Hp { get; set; }
    public bool Alive { get; set; } = true;
    public bool UsedJiuThisTurn { get; set; }
    public int SlashDamageBonus { get; set; }
    public bool SkipDrawPhase { get; set; }
    public bool SkipPlayPhase { get; set; }
    public bool IsChained { get; set; }
    public int RendeGivenThisTurn { get; set; }

    /// <summary>神吕布·狂暴的“暴怒”标记数。</summary>
    public int RageMarks { get; set; }

    /// <summary>神吕布·无前：本回合获得【无双】且此角色的防具无效。</summary>
    public int? WuqianTargetId { get; set; }

    /// <summary>神司马懿·忍戒的“忍”标记数。</summary>
    public int RenMarks { get; set; }

    /// <summary>邓艾·屯田：置于武将牌上的“田”牌；凿险觉醒与急袭使用。</summary>
    public List<int> TianCards { get; } = [];

    /// <summary>回合外失去牌后尚未结算的屯田次数（同步失牌路径兜底队列，异步路径即时判定）。</summary>
    public int TuntianPending { get; set; }

    /// <summary>左慈·化身：已持有的化身武将牌 ID 列表（开局 2 张，新生每次 +1 张）。</summary>
    public List<string> HuashenGenerals { get; } = [];

    /// <summary>左慈·化身：当前激活的化身武将 ID。</summary>
    public string? ActiveHuashenGeneralId { get; set; }

    /// <summary>左慈·化身：当前生效的化身技能名（同时仅生效 1 个，可在准备/结束阶段切换）。</summary>
    public string? ActiveHuashenSkill { get; set; }

    /// <summary>左慈·化身：所有已持有化身牌提供的可选技能列表。</summary>
    public List<string> HuashenSkills { get; } = [];

    /// <summary>周泰·不屈：置于武将牌上的“不屈”牌。</summary>
    public List<int> BuquCards { get; } = [];

    /// <summary>神关羽·武魂：其他角色获得的“梦魇”标记（角色 id → 数量）。</summary>
    public Dictionary<int, int> MengyanMarks { get; } = [];

    /// <summary>神诸葛亮·七星：扣置于武将牌上的“星”牌。</summary>
    public List<int> StarCards { get; } = [];

    /// <summary>宝物【木牛流马】：扣置于木牛流马下的牌（至多 5 张，可如手牌般使用或打出）。</summary>
    public List<int> MuniuCards { get; } = [];

    /// <summary>高顺·陷阵：本回合拼点赢的目标（无视其防具且对其使用牌无距离与次数限制）。</summary>
    public int? XianzhenTargetId { get; set; }

    /// <summary>神诸葛亮·狂风：直到其下回合开始，这些角色受到火焰伤害 +1。</summary>
    public HashSet<int> KuangfengTargets { get; } = [];

    /// <summary>神诸葛亮·大雾：直到其下回合开始，这些角色防止非雷电伤害。</summary>
    public HashSet<int> DawuTargets { get; } = [];

    /// <summary>Names of active skills already used this turn (e.g. 制衡/青囊/结姻 are once per play phase).</summary>
    public HashSet<string> UsedSkillsThisTurn { get; } = [];

    /// <summary>Card instance ids of the hand. Contents are secret outside the host.</summary>
    public List<int> Hand { get; } = [];

    public Dictionary<EquipSlot, int> Equipment { get; } = [];
    public List<int> JudgmentArea { get; } = [];
    public HashSet<string> Flags { get; } = [];

    /// <summary>Skill ids currently owned by this player. Seeded from the general and mutable for future skills.</summary>
    public HashSet<string> Skills { get; } = [];

    public bool IsLord => Identity == Identity.Lord;
}
