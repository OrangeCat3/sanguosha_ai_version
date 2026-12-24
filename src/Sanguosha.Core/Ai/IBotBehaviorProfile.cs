using Sanguosha.Core.Game;

namespace Sanguosha.Core.Ai;

/// <summary>
/// 模式专属的局势与敌我评估器：
/// 军争身份局按主/忠/反/内推理，国战按势力阵营与大国均衡评估，
/// 未来可扩展斗地主、3v3、1v1 等模式而无需改动黑板内核。
/// </summary>
public interface IBotTacticalEvaluator
{
    /// <summary>评估目标对自己的友方度：正值为友方，负值为敌方，绝对值越大越明确。</summary>
    int EvaluateFriendScore(BotBlackboard blackboard, int targetId);

    /// <summary>评估目标作为集火/削弱对象的综合优先级（越高越值得优先攻击）。</summary>
    int EvaluateEnemyPriority(BotBlackboard blackboard, int targetId);

    /// <summary>评估友方需要回复或给牌援助的紧急度（越高越急需支援）。</summary>
    int EvaluateAllySupportPriority(BotBlackboard blackboard, int targetId, bool forHeal);
}

/// <summary>
/// 按游戏模式独立装配的电脑 AI 行为树套件。
/// 每个模式拥有各自独立的局势评估器以及出牌、选牌、选项、拆顺四棵行为树。
/// </summary>
public interface IBotBehaviorProfile
{
    GameMode Mode { get; }
    string Name { get; }
    IBotTacticalEvaluator Evaluator { get; }

    IBtNode<PlayPhaseContext> BuildPlayPhaseTree();
    IBtNode<ChooseCardsContext> BuildChooseCardsTree();
    IBtNode<ChooseOptionContext> BuildChooseOptionTree();
    IBtNode<ChooseTargetCardContext> BuildChooseTargetCardTree();
}
