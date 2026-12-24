namespace Sanguosha.Core.Cards;

/// <summary>Card definitions available to the rules engine. Deck composition lives elsewhere.</summary>
public static class CardCatalog
{
    private static readonly Dictionary<string, CardDefinition> Definitions = Build();

    public static IReadOnlyCollection<CardDefinition> All => Definitions.Values;

    public static CardDefinition Get(string id) =>
        Definitions.TryGetValue(id, out var definition)
            ? definition
            : throw new KeyNotFoundException($"Unknown card definition '{id}'.");

    public static bool TryGet(string id, out CardDefinition? definition) =>
        Definitions.TryGetValue(id, out definition);

    private static Dictionary<string, CardDefinition> Build()
    {
        var list = new List<CardDefinition>
        {
            // Basic (standard)
            new("sha", "杀", CardCategory.Basic),
            new("shan", "闪", CardCategory.Basic),
            new("tao", "桃", CardCategory.Basic),

            // Basic (military struggle / 军争篇)
            new("huosha", "火杀", CardCategory.Basic),
            new("leisha", "雷杀", CardCategory.Basic),
            new("jiu", "酒", CardCategory.Basic),

            // Tricks (standard)
            new("wuxie", "无懈可击", CardCategory.Trick),
            new("guohe", "过河拆桥", CardCategory.Trick),
            new("shunshou", "顺手牵羊", CardCategory.Trick),
            new("juedou", "决斗", CardCategory.Trick),
            new("wanjian", "万箭齐发", CardCategory.Trick),
            new("nanman", "南蛮入侵", CardCategory.Trick),
            new("taoyuan", "桃园结义", CardCategory.Trick),
            new("wugu", "五谷丰登", CardCategory.Trick),
            new("wuzhong", "无中生有", CardCategory.Trick),
            new("jiedao", "借刀杀人", CardCategory.Trick),
            new("lebu", "乐不思蜀", CardCategory.DelayedTrick),
            new("shandian", "闪电", CardCategory.DelayedTrick),

            // Tricks (military struggle)
            new("huogong", "火攻", CardCategory.Trick),
            new("tiesuo", "铁索连环", CardCategory.Trick),
            new("bingliang", "兵粮寸断", CardCategory.DelayedTrick),

            // Equipment (standard + EX)
            new("zhuge", "诸葛连弩", CardCategory.Equipment, EquipSlot.Weapon, 1),
            new("cixiong", "雌雄双股剑", CardCategory.Equipment, EquipSlot.Weapon, 2),
            new("qinggang", "青釭剑", CardCategory.Equipment, EquipSlot.Weapon, 2),
            new("qinglong", "青龙偃月刀", CardCategory.Equipment, EquipSlot.Weapon, 3),
            new("zhangba", "丈八蛇矛", CardCategory.Equipment, EquipSlot.Weapon, 3),
            new("guanshi", "贯石斧", CardCategory.Equipment, EquipSlot.Weapon, 3),
            new("fangtian", "方天画戟", CardCategory.Equipment, EquipSlot.Weapon, 4),
            new("qilin", "麒麟弓", CardCategory.Equipment, EquipSlot.Weapon, 5),
            new("hanbing", "寒冰剑", CardCategory.Equipment, EquipSlot.Weapon, 2),
            new("bagua", "八卦阵", CardCategory.Equipment, EquipSlot.Armor),
            new("renwang", "仁王盾", CardCategory.Equipment, EquipSlot.Armor),
            new("chitu", "赤兔", CardCategory.Equipment, EquipSlot.OffensiveHorse),
            new("dayuan", "大宛", CardCategory.Equipment, EquipSlot.OffensiveHorse),
            new("zixing", "紫骍", CardCategory.Equipment, EquipSlot.OffensiveHorse),
            new("dilu", "的卢", CardCategory.Equipment, EquipSlot.DefensiveHorse),
            new("jueying", "绝影", CardCategory.Equipment, EquipSlot.DefensiveHorse),
            new("zhuahuangfeidian", "爪黄飞电", CardCategory.Equipment, EquipSlot.DefensiveHorse),

            // Equipment (military struggle)
            new("tengjia", "藤甲", CardCategory.Equipment, EquipSlot.Armor),
            new("baiyin", "白银狮子", CardCategory.Equipment, EquipSlot.Armor),
            new("zhuque", "朱雀羽扇", CardCategory.Equipment, EquipSlot.Weapon, 4),
            new("guding", "古锭刀", CardCategory.Equipment, EquipSlot.Weapon, 2),
            new("hualiu", "骅骝", CardCategory.Equipment, EquipSlot.DefensiveHorse),
            new("muniu", "木牛流马", CardCategory.Equipment, EquipSlot.Treasure),
        };

        return list.ToDictionary(card => card.Id, StringComparer.Ordinal);
    }
}
