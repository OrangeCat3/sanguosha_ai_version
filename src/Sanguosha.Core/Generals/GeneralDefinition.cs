namespace Sanguosha.Core.Generals;

public enum Kingdom
{
    Wei,
    Shu,
    Wu,
    Qun,
    God,
}

public enum GeneralPack
{
    Standard,
    Wind,
    Fire,
    Forest,
    Mountain,
    Yjcm2011,
}

public sealed record GeneralDefinition(
    string Id,
    string Name,
    Kingdom Kingdom,
    int MaxHp,
    GeneralPack Pack,
    bool IsGod,
    IReadOnlyList<string> Skills);
