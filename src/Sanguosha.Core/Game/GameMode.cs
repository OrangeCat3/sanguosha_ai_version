namespace Sanguosha.Core.Game;

/// <summary>游戏模式：决定规则变体与电脑 AI 所使用的独立行为树套件。</summary>
public enum GameMode
{
    /// <summary>军争身份局（主公/忠臣/反贼/内奸）。</summary>
    Junzheng = 0,

    /// <summary>国战模式（双将势力阵营对抗、暗将亮将、大国均衡）。</summary>
    Guozhan = 1,
}
