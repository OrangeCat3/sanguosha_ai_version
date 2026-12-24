using Sanguosha.Core.Game;
using Sanguosha.Core.Skills.Active;
using Sanguosha.Core.Skills.Modifiers;
using Sanguosha.Core.Skills.Triggers;
using Sanguosha.Core.Skills.ViewAs;

namespace Sanguosha.Core.Skills;

/// <summary>
/// Central registry mapping Chinese skill names to independent <see cref="Skill"/> implementations
/// (trigger skills, play-phase <see cref="ActiveSkill"/>s, <see cref="RuleModifierSkill"/>s,
/// and <see cref="ViewAsSkill"/>s).
/// </summary>
public static class SkillRegistry
{
    private static readonly Dictionary<string, Skill> Registered = new()
    {
        // Trigger skills (event-driven)
        ["奸雄"] = new JianxiongSkill(),
        ["反馈"] = new FankuiSkill(),
        ["天妒"] = new TianduSkill(),
        ["遗计"] = new YijiSkill(),
        ["刚烈"] = new GanglieSkill(),
        ["鬼才"] = new GuicaiSkill(),
        ["鬼道"] = new GuidaoSkill(),
        ["节命"] = new JiemingSkill(),
        ["行殇"] = new XingshangSkill(),
        ["放逐"] = new FangzhuSkill(),
        ["暴虐"] = new BaonueSkill(),
        ["归心"] = new GuixinSkill(),
        ["新生"] = new XinshengSkill(),
        ["恩怨"] = new EnyuanSkill(),
        ["极略"] = new JilueSkill(),
        ["绝情"] = new JueqingSkill(),
        ["无言"] = new WuyanSkill(),
        // Awakening & prepare-phase trigger skills
        ["志继"] = new ZhijiSkill(),
        ["若愚"] = new RuoyuSkill(),
        ["魂姿"] = new HunziSkill(),
        ["拜印"] = new BaiyinSkill(),
        ["凿险"] = new ZaoxianSkill(),
        ["英魂"] = new YinghunSkill(),
        ["观星"] = new GuanxingSkill(),
        ["洛神"] = new LuoshenSkill(),
        // Draw-phase & after-draw trigger skills
        ["巧变"] = new QiaobianSkill(),
        ["再起"] = new ZaiqiSkill(),
        ["涉猎"] = new ShelieSkill(),
        ["突袭"] = new TuxiSkill(),
        ["英姿"] = new YingziSkill(),
        ["裸衣"] = new LuoyiSkill(),
        ["好施"] = new HaoshiSkill(),
        ["七星"] = new QixingSkill(),
        // Discard-phase trigger skills
        ["忍戒"] = new RenjieSkill(),
        ["固政"] = new GuzhengSkill(),
        ["琴音"] = new QinyinSkill(),
        ["旋风"] = new XuanfengSkill(),
        // Finish-phase trigger skills
        ["据守"] = new JushouSkill(),
        ["闭月"] = new BiyueSkill(),
        ["崩坏"] = new BenghuaiSkill(),
        ["狂风"] = new KuangfengSkill(),
        ["大雾"] = new DawuSkill(),
        ["举荐"] = new JujianSkill(),
        // Combat, card-loss & death trigger skills
        ["落英"] = new LuoyingSkill(),
        ["伤逝"] = new ShangshiSkill(),
        ["连营"] = new LianyingSkill(),
        ["枭姬"] = new XiaojiSkill(),
        ["狂暴"] = new KuangbaoSkill(),
        ["智迟"] = new ZhichiSkill(),
        ["断肠"] = new DuanchangSkill(),
        ["挥泪"] = new HuileiSkill(),
        ["武魂"] = new WuhunSkill(),
        ["连破"] = new LianpoSkill(),
        // Slash, trick, damage & dying response trigger skills
        ["激昂"] = new JiangSkill(),
        ["享乐"] = new XiangleSkill(),
        ["流离"] = new LiuliSkill(),
        ["毅重"] = new YizhongSkill(),
        ["铁骑"] = new TiejiSkill(),
        ["烈弓"] = new LiegongSkill(),
        ["雷击"] = new LeijiSkill(),
        ["猛进"] = new MengjinSkill(),
        ["破军"] = new PojunSkill(),
        ["悲歌"] = new BeigeSkill(),
        ["烈刃"] = new LierenSkill(),
        ["无谋"] = new WumouSkill(),
        ["集智"] = new JizhiSkill(),
        ["天香"] = new TianxiangSkill(),
        ["狂骨"] = new KuangguSkill(),
        ["涅槃"] = new NiepanSkill(),
        ["不屈"] = new BuquSkill(),
        ["补益"] = new BuyiSkill(),
        // Lord response trigger skills
        ["护驾"] = new HujiaSkill(),
        ["救援"] = new JiuyuanSkill(),
        ["颂威"] = new SongweiSkill(),
        // Game-start trigger skills
        ["化身"] = new HuashenSkill(),

        // Play-phase active skills (compose atomic GameActions)
        ["制衡"] = new ZhihengSkill(),
        ["苦肉"] = new KurouSkill(),
        ["仁德"] = new RendeSkill(),
        ["反间"] = new FanjianSkill(),
        ["离间"] = new LijianSkill(),
        ["青囊"] = new QingnangSkill(),
        ["结姻"] = new JieyinSkill(),
        ["神速"] = new ShensuSkill(),
        ["蛊惑"] = new GuhuoSkill(),
        ["强袭"] = new QiangxiSkill(),
        ["驱虎"] = new QuhuSkill(),
        ["天义"] = new TianyiSkill(),
        ["缔盟"] = new DimengSkill(),
        ["乱武"] = new LuanwuSkill(),
        ["急袭"] = new JixiSkill(),
        ["挑衅"] = new TiaoxinSkill(),
        ["放权"] = new FangquanSkill(),
        ["直谏"] = new ZhijianSkill(),
        ["攻心"] = new GongxinSkill(),
        ["业炎"] = new YeyanSkill(),
        ["无前"] = new WuqianSkill(),
        ["神愤"] = new ShenfenSkill(),
        ["酒诗"] = new JiushiSkill(),
        ["心战"] = new XinzhanSkill(),
        ["眩惑"] = new XuanhuoSkill(),
        ["甘露"] = new GanluSkill(),
        ["陷阵"] = new XianzhenSkill(),
        ["明策"] = new MingceSkill(),
        // Lord active & compound response skills
        ["激将"] = new JijiangSkill(),
        ["黄天"] = new HuangtianSkill(),
        ["制霸"] = new ZhibaSkill(),

        // Passive rule-modifier skills (distance, limits, target prohibition)
        ["马术"] = new MashuSkill(),
        ["飞影"] = new FeiyingSkill(),
        ["屯田"] = new TuntianSkill(),
        ["咆哮"] = new PaoxiaoSkill(),
        ["奇才"] = new QicaiSkill(),
        ["绝境"] = new JuejingSkill(),
        ["血裔"] = new XueyiSkill(),
        ["空城"] = new KongchengSkill(),
        ["谦逊"] = new QianxunSkill(),
        ["帷幕"] = new WeimuSkill(),
        ["克己"] = new KejiSkill(),
        ["无双"] = new WushuangSkill(),
        ["肉林"] = new RoulinSkill(),
        ["祸首"] = new HuoshouSkill(),
        ["巨象"] = new JuxiangSkill(),
        ["红颜"] = new HongyanSkill(),
        ["八阵"] = new BazhenSkill(),
        ["完杀"] = new WanshaSkill(),
        ["禁酒"] = new JinjiuSkill(),

        // View-as / card-conversion skills (play phase & response conversions)
        ["武圣"] = new WushengSkill(),
        ["龙胆"] = new LongdanSkill(),
        ["倾国"] = new QingguoSkill(),
        ["奇袭"] = new QixiSkill(),
        ["国色"] = new GuoseSkill(),
        ["急救"] = new JijiuSkill(),
        ["武神"] = new WushenSkill(),
        ["连环"] = new LianhuanSkill(),
        ["火计"] = new HuojiSkill(),
        ["看破"] = new KanpoSkill(),
        ["双雄"] = new ShuangxiongSkill(),
        ["酒池"] = new JiuchiSkill(),
        ["断粮"] = new DuanliangSkill(),
        ["龙魂"] = new LonghunSkill(),
        ["乱击"] = new LuanjiSkill(),
    };

    private static readonly HashSet<GameEventType> RegisteredEventTypes = Registered.Values
        .SelectMany(skill => skill.TriggerEvents)
        .ToHashSet();

    public static Skill? Find(string name) =>
        Registered.TryGetValue(name, out var skill) ? skill : null;

    public static ActiveSkill? FindActive(string name) =>
        Find(name) as ActiveSkill;

    public static IEnumerable<RuleModifierSkill> GetRuleModifiers(PlayerState player)
    {
        foreach (var skillName in player.Skills)
        {
            if (Registered.TryGetValue(skillName, out var skill) && skill is RuleModifierSkill modifier)
            {
                yield return modifier;
            }
        }
    }

    public static bool HasListeners(GameEventType eventType) =>
        RegisteredEventTypes.Contains(eventType);

    public static IReadOnlyCollection<string> TriggerSkillNames => Registered.Keys;

    public static IReadOnlyCollection<string> AllSkillNames => Registered.Keys;
}
