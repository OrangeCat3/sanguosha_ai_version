using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Skills;

/// <summary>左慈化身武将/技能池：排除左慈自身、主公技、觉醒技、限定技及依赖专属标记的技能。</summary>
public static class HuashenSkillPool
{
    private static readonly HashSet<string> ExcludedSkills =
    [
        "化身", "新生",
        // 主公技
        "护驾", "激将", "救援", "黄天", "血裔", "颂威", "暴虐", "若愚", "制霸",
        // 觉醒技 / 限定技
        "拜印", "凿险", "志继", "魂姿", "乱武", "涅槃", "业炎",
        // 依赖专属标记或专属牌堆的技能
        "忍戒", "极略", "狂暴", "无谋", "无前", "神愤", "七星", "狂风", "大雾", "武魂", "屯田", "急袭",
    ];

    private static readonly GeneralDefinition[] EligibleGenerals = GeneralCatalog.All
        .Where(general => general.Id != "zuoci" && GetEligibleSkills(general).Count > 0)
        .ToArray();

    private static readonly string[] Pool = EligibleGenerals
        .SelectMany(GetEligibleSkills)
        .Distinct()
        .ToArray();

    public static IReadOnlyList<string> GetEligibleSkills(GeneralDefinition general) =>
        general.Skills.Where(skill => !ExcludedSkills.Contains(skill)).ToArray();

    /// <summary>随机抽取一张未上场且左慈尚未持有的化身武将牌。</summary>
    public static GeneralDefinition? PickNewGeneral(GameState state, PlayerState owner, GameRandom random)
    {
        var onTable = state.Players.Select(player => player.GeneralId).ToHashSet(StringComparer.Ordinal);
        var owned = owner.HuashenGenerals.ToHashSet(StringComparer.Ordinal);

        var candidates = EligibleGenerals
            .Where(general => !owned.Contains(general.Id) && !onTable.Contains(general.Id))
            .ToArray();
        if (candidates.Length == 0)
        {
            candidates = EligibleGenerals
                .Where(general => !owned.Contains(general.Id))
                .ToArray();
        }

        if (candidates.Length == 0)
        {
            return null;
        }

        return candidates[random.NextInt(candidates.Length)];
    }

    /// <summary>向左慈发放一张新的化身武将牌，并同步更新其可选化身技能列表。</summary>
    public static GeneralDefinition? GrantHuashenGeneral(GameState state, PlayerState owner, GameRandom random)
    {
        var general = PickNewGeneral(state, owner, random);
        if (general is null)
        {
            return null;
        }

        owner.HuashenGenerals.Add(general.Id);
        foreach (var skill in GetEligibleSkills(general))
        {
            if (!owner.HuashenSkills.Contains(skill))
            {
                owner.HuashenSkills.Add(skill);
            }
        }

        return general;
    }

    /// <summary>枚举左慈当前所有化身武将牌提供的可切换（武将，技能）组合。</summary>
    public static IReadOnlyList<(GeneralDefinition General, string Skill)> GetSwitchableOptions(PlayerState owner)
    {
        var result = new List<(GeneralDefinition General, string Skill)>();
        var seenSkills = new HashSet<string>(StringComparer.Ordinal);
        foreach (var generalId in owner.HuashenGenerals)
        {
            var general = GeneralCatalog.Get(generalId);
            foreach (var skill in GetEligibleSkills(general))
            {
                if (seenSkills.Add(skill))
                {
                    result.Add((general, skill));
                }
            }
        }

        return result;
    }

    /// <summary>切换左慈当前生效的化身技能与势力，同时移除上一个已激活的化身技能。</summary>
    public static void ActivateSkill(GameState state, PlayerState owner, string generalId, string skillName)
    {
        if (!string.IsNullOrEmpty(owner.ActiveHuashenSkill) &&
            !string.Equals(owner.ActiveHuashenSkill, skillName, StringComparison.Ordinal) &&
            owner.ActiveHuashenSkill is not ("化身" or "新生"))
        {
            owner.Skills.Remove(owner.ActiveHuashenSkill);
        }

        owner.ActiveHuashenGeneralId = generalId;
        owner.ActiveHuashenSkill = skillName;
        owner.Skills.Add(skillName);
        owner.Kingdom = GeneralCatalog.Get(generalId).Kingdom;
    }

    public static string? PickNew(PlayerState owner, GameRandom random)
    {
        var candidates = Pool
            .Where(skill => !owner.Skills.Contains(skill))
            .ToArray();
        if (candidates.Length == 0)
        {
            return null;
        }

        return candidates[random.NextInt(candidates.Length)];
    }
}
