namespace Sanguosha.Core.Generals;

/// <summary>
/// Roster metadata for classic 标准包 + 风火林山. Skills are declared here as ids (their Chinese
/// names); implementations arrive separately. No 界 / 谋 / SP / 势 versions are present.
/// </summary>
public static class GeneralCatalog
{
    private static readonly IReadOnlyList<GeneralDefinition> Roster = BuildRoster();
    private static readonly Dictionary<string, GeneralDefinition> ById =
        Roster.ToDictionary(g => g.Id, StringComparer.Ordinal);
    private static readonly HashSet<string> FemaleGeneralIds =
    [
        "zhenji", "huangyueying", "daqiao", "sunshangxiang", "diaochan",
        "xiaoqiao", "zhurong", "caiwenji",
        "zhangchunhua", "wuguotai",
    ];

    public static IReadOnlyList<GeneralDefinition> All => Roster;

    public static GeneralDefinition Get(string id) =>
        ById.TryGetValue(id, out var general)
            ? general
            : throw new KeyNotFoundException($"Unknown general '{id}'.");

    public static bool TryGet(string id, out GeneralDefinition? general) =>
        ById.TryGetValue(id, out general);

    /// <summary>Classic roster gender, used by 雌雄双股剑. All non-listed generals in scope are male.</summary>
    public static bool IsFemale(string generalId) => FemaleGeneralIds.Contains(generalId);

    public static IEnumerable<GeneralDefinition> ByPack(GeneralPack pack) =>
        Roster.Where(g => g.Pack == pack);

    private static List<GeneralDefinition> BuildRoster()
    {
        var list = new List<GeneralDefinition>();

        // ---------- 标准包 (25) ----------
        Add(list, "caocao", "曹操", Kingdom.Wei, 4, GeneralPack.Standard, "奸雄", "护驾");
        Add(list, "simayi", "司马懿", Kingdom.Wei, 3, GeneralPack.Standard, "反馈", "鬼才");
        Add(list, "xiahoudun", "夏侯惇", Kingdom.Wei, 4, GeneralPack.Standard, "刚烈");
        Add(list, "zhangliao", "张辽", Kingdom.Wei, 4, GeneralPack.Standard, "突袭");
        Add(list, "xuchu", "许褚", Kingdom.Wei, 4, GeneralPack.Standard, "裸衣");
        Add(list, "guojia", "郭嘉", Kingdom.Wei, 3, GeneralPack.Standard, "天妒", "遗计");
        Add(list, "zhenji", "甄姬", Kingdom.Wei, 3, GeneralPack.Standard, "倾国", "洛神");

        Add(list, "liubei", "刘备", Kingdom.Shu, 4, GeneralPack.Standard, "仁德", "激将");
        Add(list, "guanyu", "关羽", Kingdom.Shu, 4, GeneralPack.Standard, "武圣");
        Add(list, "zhangfei", "张飞", Kingdom.Shu, 4, GeneralPack.Standard, "咆哮");
        Add(list, "zhugeliang", "诸葛亮", Kingdom.Shu, 3, GeneralPack.Standard, "观星", "空城");
        Add(list, "zhaoyun", "赵云", Kingdom.Shu, 4, GeneralPack.Standard, "龙胆");
        Add(list, "machao", "马超", Kingdom.Shu, 4, GeneralPack.Standard, "马术", "铁骑");
        Add(list, "huangyueying", "黄月英", Kingdom.Shu, 3, GeneralPack.Standard, "集智", "奇才");

        Add(list, "sunquan", "孙权", Kingdom.Wu, 4, GeneralPack.Standard, "制衡", "救援");
        Add(list, "ganning", "甘宁", Kingdom.Wu, 4, GeneralPack.Standard, "奇袭");
        Add(list, "lvmeng", "吕蒙", Kingdom.Wu, 4, GeneralPack.Standard, "克己");
        Add(list, "huanggai", "黄盖", Kingdom.Wu, 4, GeneralPack.Standard, "苦肉");
        Add(list, "zhouyu", "周瑜", Kingdom.Wu, 3, GeneralPack.Standard, "英姿", "反间");
        Add(list, "daqiao", "大乔", Kingdom.Wu, 3, GeneralPack.Standard, "国色", "流离");
        Add(list, "luxun", "陆逊", Kingdom.Wu, 3, GeneralPack.Standard, "谦逊", "连营");
        Add(list, "sunshangxiang", "孙尚香", Kingdom.Wu, 3, GeneralPack.Standard, "结姻", "枭姬");

        Add(list, "huatuo", "华佗", Kingdom.Qun, 3, GeneralPack.Standard, "急救", "青囊");
        Add(list, "lvbu", "吕布", Kingdom.Qun, 4, GeneralPack.Standard, "无双");
        Add(list, "diaochan", "貂蝉", Kingdom.Qun, 3, GeneralPack.Standard, "离间", "闭月");

        // ---------- 风 (8 + 2 神) ----------
        Add(list, "xiahouyuan", "夏侯渊", Kingdom.Wei, 4, GeneralPack.Wind, "神速");
        Add(list, "caoren", "曹仁", Kingdom.Wei, 4, GeneralPack.Wind, "据守");
        Add(list, "huangzhong", "黄忠", Kingdom.Shu, 4, GeneralPack.Wind, "烈弓");
        Add(list, "weiyan", "魏延", Kingdom.Shu, 4, GeneralPack.Wind, "狂骨");
        Add(list, "xiaoqiao", "小乔", Kingdom.Wu, 3, GeneralPack.Wind, "天香", "红颜");
        Add(list, "zhoutai", "周泰", Kingdom.Wu, 4, GeneralPack.Wind, "不屈");
        Add(list, "zhangjiao", "张角", Kingdom.Qun, 3, GeneralPack.Wind, "雷击", "鬼道", "黄天");
        Add(list, "yuji", "于吉", Kingdom.Qun, 3, GeneralPack.Wind, "蛊惑");
        AddGod(list, "shenguanyu", "神关羽", 5, GeneralPack.Wind, "武神", "武魂");
        AddGod(list, "shenlvmeng", "神吕蒙", 3, GeneralPack.Wind, "涉猎", "攻心");

        // ---------- 火 (8 + 2 神) ----------
        Add(list, "dianwei", "典韦", Kingdom.Wei, 4, GeneralPack.Fire, "强袭");
        Add(list, "xunyu", "荀彧", Kingdom.Wei, 3, GeneralPack.Fire, "驱虎", "节命");
        Add(list, "pangtong", "庞统", Kingdom.Shu, 3, GeneralPack.Fire, "连环", "涅槃");
        Add(list, "wolongzhugeliang", "卧龙诸葛亮", Kingdom.Shu, 3, GeneralPack.Fire, "八阵", "火计", "看破");
        Add(list, "taishici", "太史慈", Kingdom.Wu, 4, GeneralPack.Fire, "天义");
        Add(list, "yuanshao", "袁绍", Kingdom.Qun, 4, GeneralPack.Fire, "乱击", "血裔");
        Add(list, "yanliangwenchou", "颜良&文丑", Kingdom.Qun, 4, GeneralPack.Fire, "双雄");
        Add(list, "pangde", "庞德", Kingdom.Qun, 4, GeneralPack.Fire, "马术", "猛进");
        AddGod(list, "shenzhouyu", "神周瑜", 4, GeneralPack.Fire, "琴音", "业炎");
        AddGod(list, "shenzhugeliang", "神诸葛亮", 3, GeneralPack.Fire, "七星", "狂风", "大雾");

        // ---------- 林 (8 + 2 神) ----------
        Add(list, "caopi", "曹丕", Kingdom.Wei, 3, GeneralPack.Forest, "行殇", "放逐", "颂威");
        Add(list, "xuhuang", "徐晃", Kingdom.Wei, 4, GeneralPack.Forest, "断粮");
        Add(list, "menghuo", "孟获", Kingdom.Shu, 4, GeneralPack.Forest, "祸首", "再起");
        Add(list, "zhurong", "祝融", Kingdom.Shu, 4, GeneralPack.Forest, "巨象", "烈刃");
        Add(list, "sunjian", "孙坚", Kingdom.Wu, 4, GeneralPack.Forest, "英魂");
        Add(list, "lusu", "鲁肃", Kingdom.Wu, 3, GeneralPack.Forest, "好施", "缔盟");
        Add(list, "dongzhuo", "董卓", Kingdom.Qun, 8, GeneralPack.Forest, "酒池", "肉林", "崩坏", "暴虐");
        Add(list, "jiaxu", "贾诩", Kingdom.Qun, 3, GeneralPack.Forest, "完杀", "乱武", "帷幕");
        AddGod(list, "shencaocao", "神曹操", 3, GeneralPack.Forest, "归心", "飞影");
        AddGod(list, "shenlvbu", "神吕布", 5, GeneralPack.Forest, "狂暴", "无谋", "无前", "神愤");

        // ---------- 山 (8 + 2 神) ----------
        Add(list, "zhanghe", "张郃", Kingdom.Wei, 4, GeneralPack.Mountain, "巧变");
        Add(list, "dengai", "邓艾", Kingdom.Wei, 4, GeneralPack.Mountain, "屯田", "凿险");
        Add(list, "jiangwei", "姜维", Kingdom.Shu, 4, GeneralPack.Mountain, "挑衅", "志继");
        Add(list, "liushan", "刘禅", Kingdom.Shu, 3, GeneralPack.Mountain, "享乐", "放权", "若愚");
        Add(list, "sunce", "孙策", Kingdom.Wu, 4, GeneralPack.Mountain, "激昂", "魂姿", "制霸");
        Add(list, "zhangzhaozhanghong", "张昭&张纮", Kingdom.Wu, 3, GeneralPack.Mountain, "直谏", "固政");
        Add(list, "caiwenji", "蔡文姬", Kingdom.Qun, 3, GeneralPack.Mountain, "悲歌", "断肠");
        Add(list, "zuoci", "左慈", Kingdom.Qun, 3, GeneralPack.Mountain, "化身", "新生");
        AddGod(list, "shensimayi", "神司马懿", 4, GeneralPack.Mountain, "忍戒", "拜印", "连破");
        AddGod(list, "shenzhaoyun", "神赵云", 2, GeneralPack.Mountain, "绝境", "龙魂");

        // ---------- 一将成名2011 (11) ----------
        Add(list, "caozhi", "曹植", Kingdom.Wei, 3, GeneralPack.Yjcm2011, "落英", "酒诗");
        Add(list, "zhangchunhua", "张春华", Kingdom.Wei, 3, GeneralPack.Yjcm2011, "绝情", "伤逝");
        Add(list, "yujin", "于禁", Kingdom.Wei, 4, GeneralPack.Yjcm2011, "毅重");
        Add(list, "xushu", "徐庶", Kingdom.Shu, 3, GeneralPack.Yjcm2011, "无言", "举荐");
        Add(list, "masu", "马谡", Kingdom.Shu, 3, GeneralPack.Yjcm2011, "心战", "挥泪");
        Add(list, "fazheng", "法正", Kingdom.Shu, 3, GeneralPack.Yjcm2011, "恩怨", "眩惑");
        Add(list, "lingtong", "凌统", Kingdom.Wu, 4, GeneralPack.Yjcm2011, "旋风");
        Add(list, "wuguotai", "吴国太", Kingdom.Wu, 3, GeneralPack.Yjcm2011, "甘露", "补益");
        Add(list, "xusheng", "徐盛", Kingdom.Wu, 4, GeneralPack.Yjcm2011, "破军");
        Add(list, "gaoshun", "高顺", Kingdom.Qun, 4, GeneralPack.Yjcm2011, "陷阵", "禁酒");
        Add(list, "chengong", "陈宫", Kingdom.Qun, 3, GeneralPack.Yjcm2011, "明策", "智迟");

        return list;
    }

    private static void Add(
        List<GeneralDefinition> list,
        string id,
        string name,
        Kingdom kingdom,
        int maxHp,
        GeneralPack pack,
        params string[] skills) =>
        list.Add(new GeneralDefinition(id, name, kingdom, maxHp, pack, false, skills));

    private static void AddGod(
        List<GeneralDefinition> list,
        string id,
        string name,
        int maxHp,
        GeneralPack pack,
        params string[] skills) =>
        list.Add(new GeneralDefinition(id, name, Kingdom.God, maxHp, pack, true, skills));
}
