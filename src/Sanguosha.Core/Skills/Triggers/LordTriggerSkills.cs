using Sanguosha.Core.Actions;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Skills.Triggers;

/// <summary>曹操·护驾（主公技）：当你需要使用或打出【闪】时，可令其他魏势力角色依次打出一张【闪】。</summary>
public sealed class HujiaSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.JinkRequested];

    public override string Name => "护驾";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        owner.Alive &&
        owner.IsLord;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var helpers = engine.AlivePlayersInActionOrderStartingFrom(engine.State.CurrentPlayerId)
            .Where(candidate =>
                candidate.Alive &&
                candidate.Id != owner.Id &&
                candidate.Kingdom == Kingdom.Wei)
            .ToArray();
        if (helpers.Length == 0 || helpers.All(helper => engine.GetJinkCandidates(helper).Length == 0))
        {
            return;
        }

        var useHujia = await engine.AskYesNoAsync(
            owner,
            "护驾：是否令其他魏势力角色打出一张【闪】？",
            cancellationToken);
        if (!useHujia)
        {
            return;
        }

        foreach (var helper in helpers)
        {
            var candidates = engine.GetJinkCandidates(helper);
            if (candidates.Length == 0)
            {
                continue;
            }

            var selected = await engine.AskChooseCardsAsync(
                new ChooseCardsRequest
                {
                    PlayerId = helper.Id,
                    Prompt = $"护驾：主公 {owner.Name} 需要一张【闪】，是否打出一张【闪】？",
                    CandidateCardIds = candidates,
                    MinCount = 1,
                    MaxCount = 1,
                    AllowCancel = true,
                },
                cancellationToken);
            if (selected.Count != 1)
            {
                continue;
            }

            var cardId = selected[0];
            if (!engine.RemoveHandCard(helper, cardId))
            {
                continue;
            }

            engine.State.ProcessingArea.Add(cardId);
            engine.State.Log.Add(
                $"Player {helper.Id} answers [护驾] with [闪] for lord {owner.Id}.");
            await engine.TriggerAsync(
                new GameEvent
                {
                    Type = GameEventType.JinkUsed,
                    Source = helper,
                    CardId = cardId,
                },
                cancellationToken);
            gameEvent.CardId = cardId;
            gameEvent.Cancel = true;
            return;
        }
    }
}

/// <summary>孙权·救援（主公技）：锁定技，其他吴势力角色对你使用【桃】时，你额外回复 1 点体力。</summary>
public sealed class JiuyuanSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.DyingPeachUsed];

    public override string Name => "救援";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        owner.IsLord &&
        gameEvent.Source is { } rescuer &&
        rescuer.Id != owner.Id &&
        rescuer.Kingdom == Kingdom.Wu;

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        gameEvent.Amount += 1;
        engine.State.Log.Add(
            $"Player {owner.Id} regains 1 more HP from [救援] (rescued by Wu player {gameEvent.Source!.Id}).");
        return Task.CompletedTask;
    }
}

/// <summary>曹丕·颂威（主公技）：其他魏势力角色判定阶段出现黑色判定牌时，其可令你摸一张牌。</summary>
public sealed class SongweiSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.JudgmentPhaseFinished];

    public override string Name => "颂威";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        owner.Alive &&
        owner.IsLord &&
        gameEvent.NewBoolState == true &&
        gameEvent.Target is { Alive: true, Kingdom: Kingdom.Wei } subject &&
        subject.Id != owner.Id &&
        engine.State.Winner == GameWinner.None;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var subject = gameEvent.Target!;
        var accepted = await engine.AskYesNoAsync(
            subject,
            $"颂威：你本阶段判定为黑色，是否令主公 {owner.Name} 摸一张牌？",
            cancellationToken);
        if (!accepted)
        {
            return;
        }

        await engine.ExecuteAsync(new DrawCardsAction(owner.Id, 1, owner.Id), cancellationToken);
        engine.State.Log.Add($"Player {owner.Id} draws 1 card from [颂威].");
    }
}
