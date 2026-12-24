using Sanguosha.Core.Game;

namespace Sanguosha.Core.Actions;

/// <summary>
/// Deals elemental or normal damage to a target, running <see cref="GameEventType.BeforeDamage"/>,
/// <see cref="GameEventType.DamageMod"/>, dying rescue, <see cref="GameEventType.Damaged"/>,
/// elemental chain propagation, and victory evaluation.
/// </summary>
public sealed class DealDamageAction : GameAction
{
    public DealDamageAction(
        int? sourceId,
        int targetId,
        int amount,
        DamageNature nature = DamageNature.Normal,
        int? causingCardId = null,
        bool ignoreArmor = false)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Damage amount must be non-negative.");
        }

        SourceId = sourceId;
        TargetId = targetId;
        Amount = amount;
        Nature = nature;
        CausingCardId = causingCardId;
        IgnoreArmor = ignoreArmor;
    }

    public override string ActionName => "DealDamage";

    public int? SourceId { get; }

    public int TargetId { get; }

    public int Amount { get; internal set; }

    public DamageNature Nature { get; }

    public int? CausingCardId { get; }

    public bool IgnoreArmor { get; internal set; }

    internal override Task ExecuteCoreAsync(GameEngine engine, CancellationToken cancellationToken) =>
        engine.ExecuteDealDamageActionAsync(this, cancellationToken);
}

/// <summary>
/// Causes direct HP loss (not damage), running <see cref="GameEventType.BeforeLoseHp"/>,
/// dying rescue, <see cref="GameEventType.AfterLoseHp"/>, and victory evaluation.
/// </summary>
public sealed class LoseHpAction : GameAction
{
    public LoseHpAction(int targetId, int amount, int? sourceId = null)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "HP loss amount must be non-negative.");
        }

        TargetId = targetId;
        Amount = amount;
        SourceId = sourceId;
    }

    public override string ActionName => "LoseHp";

    public int TargetId { get; }

    public int Amount { get; internal set; }

    public int? SourceId { get; }

    internal override Task ExecuteCoreAsync(GameEngine engine, CancellationToken cancellationToken) =>
        engine.ExecuteLoseHpActionAsync(this, cancellationToken);
}

/// <summary>
/// Restores HP (removing 【不屈】创牌 first, then raising HP up to <see cref="PlayerState.MaxHp"/>),
/// running <see cref="GameEventType.BeforeRecoverHp"/> and <see cref="GameEventType.AfterRecoverHp"/>.
/// Returns the actual number of points recovered (including removed 创牌).
/// </summary>
public sealed class RecoverHpAction : GameAction<int>
{
    public RecoverHpAction(int targetId, int amount, int? sourceId = null)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Recovery amount must be non-negative.");
        }

        TargetId = targetId;
        Amount = amount;
        SourceId = sourceId;
    }

    public override string ActionName => "RecoverHp";

    public int TargetId { get; }

    public int Amount { get; internal set; }

    public int? SourceId { get; }

    internal override async Task ExecuteCoreAsync(GameEngine engine, CancellationToken cancellationToken)
    {
        Result = await engine.ExecuteRecoverHpActionAsync(this, cancellationToken);
    }
}
