using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Skills.Active;

/// <summary>
/// 刘备·激将（主公技）：
/// 出牌阶段可将其他蜀势力角色打出的【杀】视为由自己使用；
/// 回合外/响应时机需要【杀】时（借刀杀人、南蛮入侵、决斗）也可令其他蜀势力角色打出【杀】。
/// </summary>
public sealed class JijiangSkill : ActiveSkill
{
    private static readonly GameEventType[] Events = [GameEventType.SlashRequested];

    public override string Name => "激将";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        owner.Alive &&
        owner.IsLord &&
        engine.CanUseSlashInPlayPhase(owner) &&
        engine.State.AlivePlayers.Any(candidate =>
            candidate.Id != owner.Id &&
            candidate.Kingdom == Kingdom.Shu &&
            engine.GetSlashResponseCandidates(candidate).Length > 0);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "激将：令其他蜀势力角色打出一张【杀】";

    public override void AddPlayOptions(GameEngine engine, List<PlayOption> options, PlayerState owner)
    {
        if (!CanUse(engine, owner))
        {
            return;
        }

        var attackRange = DistanceCalculator.AttackRange(engine.State, owner.Id);
        foreach (var target in engine.State.AlivePlayers
                     .Where(candidate =>
                         candidate.Id != owner.Id &&
                         !engine.IsKongchengProtected(candidate) &&
                         DistanceCalculator.Distance(engine.State, owner.Id, candidate.Id) <= attackRange)
                     .OrderBy(candidate => candidate.Seat))
        {
            options.Add(new PlayOption
            {
                Id = $"skill:激将:target:{target.Id}",
                Kind = PlayOptionKind.UseSkill,
                SkillId = "激将",
                TargetIds = [target.Id],
                Label = $"激将：令其他蜀势力角色打出一张【杀】，对 {target.Name} 使用",
            });
        }
    }

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken) =>
        throw new GameRuleException("激将 must select exactly one target.");

    public override async Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        PlayOption option,
        CancellationToken cancellationToken)
    {
        if (option.TargetIds.Count != 1)
        {
            throw new GameRuleException("激将 must select exactly one target.");
        }

        var target = engine.State.Player(option.TargetIds[0]);
        if (!target.Alive || target.Id == owner.Id || engine.IsKongchengProtected(target))
        {
            return;
        }

        var cardId = await TryProvideSlashAsync(engine, owner, cancellationToken, askLord: false);
        if (cardId is null)
        {
            return;
        }

        engine.State.ShaUsesThisPlayPhase++;
        var damageAmount = 1 + owner.SlashDamageBonus + (owner.Flags.Contains("裸衣") ? 1 : 0);
        owner.SlashDamageBonus = 0;
        engine.State.Log.Add(
            $"Player {owner.Id} uses [激将] to treat card {cardId.Value} as a 杀 on player {target.Id}.");
        await engine.ResolveSlashAsync(
            owner,
            target,
            CardCatalog.Get("sha"),
            cardId.Value,
            damageAmount,
            cancellationToken);
        engine.DiscardProcessingArea();
    }

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        owner.Alive &&
        owner.IsLord &&
        gameEvent.Amount == 1;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var cardId = await TryProvideSlashAsync(engine, owner, cancellationToken, askLord: true);
        if (cardId is { } helpedCardId)
        {
            gameEvent.CardId = helpedCardId;
            gameEvent.Cancel = true;
        }
    }

    private static async Task<int?> TryProvideSlashAsync(
        GameEngine engine,
        PlayerState lord,
        CancellationToken cancellationToken,
        bool askLord)
    {
        var helpers = engine.AlivePlayersInActionOrderStartingFrom(engine.State.CurrentPlayerId)
            .Where(candidate =>
                candidate.Alive &&
                candidate.Id != lord.Id &&
                candidate.Kingdom == Kingdom.Shu)
            .ToArray();
        if (helpers.Length == 0 ||
            helpers.All(helper => engine.GetSlashResponseCandidates(helper).Length == 0))
        {
            return null;
        }

        if (askLord)
        {
            var useJijiang = await engine.AskYesNoAsync(
                lord,
                "激将：是否令其他蜀势力角色打出一张【杀】？",
                cancellationToken);
            if (!useJijiang)
            {
                return null;
            }
        }

        foreach (var helper in helpers)
        {
            var candidates = engine.GetSlashResponseCandidates(helper);
            if (candidates.Length == 0)
            {
                continue;
            }

            var selected = await engine.AskChooseCardsAsync(
                new ChooseCardsRequest
                {
                    PlayerId = helper.Id,
                    Prompt = $"激将：主公 {lord.Name} 需要一张【杀】，是否打出一张【杀】？",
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
                $"Player {helper.Id} answers [激将] with a 杀 for lord {lord.Id} (card {cardId}).");
            return cardId;
        }

        return null;
    }
}

/// <summary>张角·黄天（主公技）：其他群势力角色的出牌阶段，可将一张【闪】或【闪电】交给张角。</summary>
public sealed class HuangtianSkill : ActiveSkill
{
    public override string Name => "黄天";

    public override bool CanUse(GameEngine engine, PlayerState owner) => false;

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        "黄天：交给主公张角一张【闪】或【闪电】";

    public override void AddPlayOptionsForOtherPlayer(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner,
        PlayerState actor)
    {
        if (!owner.Alive ||
            !owner.IsLord ||
            actor.Kingdom != Kingdom.Qun ||
            actor.Id == owner.Id ||
            !actor.Hand.Any(cardId => engine.State.Card(cardId).DefinitionId is "shan" or "shandian"))
        {
            return;
        }

        options.Add(new PlayOption
        {
            Id = "skill:黄天",
            Kind = PlayOptionKind.UseSkill,
            SkillId = "黄天",
            Label = "黄天：交给主公张角一张【闪】或【闪电】",
        });
    }

    public override async Task ExecuteAsync(
        GameEngine engine,
        PlayerState actor,
        CancellationToken cancellationToken)
    {
        var lord = engine.State.Lord;
        if (actor.Kingdom != Kingdom.Qun ||
            actor.Id == lord.Id ||
            !lord.Alive ||
            !lord.Skills.Contains("黄天"))
        {
            return;
        }

        var candidates = actor.Hand
            .Where(cardId => engine.State.Card(cardId).DefinitionId is "shan" or "shandian")
            .ToArray();
        if (candidates.Length == 0)
        {
            return;
        }

        var selected = await engine.AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = actor.Id,
                Prompt = "黄天：请选择一张【闪】或【闪电】交给主公张角",
                CandidateCardIds = candidates,
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count != 1)
        {
            return;
        }

        var cardId = selected[0];
        var moved = await engine.ExecuteAsync(
            MoveCardsAction.GiveCards(actor.Id, lord.Id, [cardId]),
            cancellationToken);
        if (moved.Count > 0)
        {
            engine.State.Log.Add($"Player {actor.Id} uses [黄天] and gives card {cardId} to lord {lord.Id}.");
        }
    }
}

/// <summary>孙策·制霸（主公技）：其他吴势力角色的出牌阶段限一次，可与其拼点；赢则摸一张牌，没赢则主公获得其一张牌。</summary>
public sealed class ZhibaSkill : ActiveSkill
{
    public override string Name => "制霸";

    public override bool CanUse(GameEngine engine, PlayerState owner) => false;

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        $"制霸：与主公 {owner.Name} 拼点（赢则摸一张牌，没赢则主公获得你的一张牌）";

    public override void AddPlayOptionsForOtherPlayer(
        GameEngine engine,
        List<PlayOption> options,
        PlayerState owner,
        PlayerState actor)
    {
        if (!owner.Alive ||
            !owner.IsLord ||
            actor.Kingdom != Kingdom.Wu ||
            actor.Id == owner.Id ||
            actor.UsedSkillsThisTurn.Contains("制霸") ||
            actor.Hand.Count == 0 ||
            owner.Hand.Count == 0)
        {
            return;
        }

        options.Add(new PlayOption
        {
            Id = "skill:制霸",
            Kind = PlayOptionKind.UseSkill,
            SkillId = "制霸",
            Label = $"制霸：与主公 {owner.Name} 拼点（赢则摸一张牌，没赢则主公获得你的一张牌）",
        });
    }

    public override async Task ExecuteAsync(
        GameEngine engine,
        PlayerState actor,
        CancellationToken cancellationToken)
    {
        var lord = engine.State.Lord;
        if (actor.Kingdom != Kingdom.Wu ||
            actor.Id == lord.Id ||
            !lord.Alive ||
            !lord.Skills.Contains("制霸") ||
            actor.Hand.Count == 0 ||
            lord.Hand.Count == 0)
        {
            return;
        }

        if (actor.UsedSkillsThisTurn.Contains("制霸"))
        {
            throw new GameRuleException("Each Wu character may use 制霸 only once per play phase.");
        }

        var won = await engine.PindianAsync(actor, lord, cancellationToken);
        if (won is null)
        {
            return;
        }

        actor.UsedSkillsThisTurn.Add("制霸");
        if (won.Value)
        {
            await engine.ExecuteAsync(new DrawCardsAction(actor.Id, 1, actor.Id), cancellationToken);
            engine.State.Log.Add(
                $"Player {actor.Id} uses [制霸], wins the pindian against lord {lord.Id}, and draws 1 card.");
        }
        else if (GameEngine.HasAnyZoneCards(actor))
        {
            var choice = await engine.AskTargetCardAsync(lord, actor, cancellationToken);
            var cardId = engine.TakeTargetCard(actor, choice);
            lord.Hand.Add(cardId);
            engine.State.Log.Add(
                $"Player {actor.Id} uses [制霸] but does not win; lord {lord.Id} obtains card {cardId} from them.");
        }
    }
}
