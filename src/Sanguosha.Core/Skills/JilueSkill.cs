using Sanguosha.Core.Actions;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills;

/// <summary>
/// 神司马懿·极略：弃置 1 枚“忍”标记，发动【鬼才】（改判）、【放逐】（受伤令他人翻面摸牌）、
/// 【集智】（使用锦囊摸牌）、【制衡】（出牌阶段换牌）或【完杀】（出牌阶段获得本回合完杀）。
/// </summary>
public sealed class JilueSkill : ActiveSkill
{
    private const string ZhihengSkillId = "极略·制衡";
    private const string WanshaSkillId = "极略·完杀";

    public override string Name => "极略";

    public override IReadOnlyCollection<GameEventType> TriggerEvents =>
    [
        GameEventType.Judging,
        GameEventType.Damaged,
        GameEventType.TrickUsed,
    ];

    public override bool CanUse(GameEngine engine, PlayerState owner) =>
        CanUseZhiheng(owner) || CanUseWansha(owner);

    public override string GetPlayOptionLabel(GameEngine engine, PlayerState owner) =>
        $"极略：弃置 1 枚“忍”标记（当前 {owner.RenMarks}）发动技能";

    public override void AddPlayOptions(GameEngine engine, List<PlayOption> options, PlayerState owner)
    {
        if (CanUseZhiheng(owner))
        {
            options.Add(new PlayOption
            {
                Id = $"skill:{ZhihengSkillId}",
                Kind = PlayOptionKind.UseSkill,
                SkillId = ZhihengSkillId,
                Label = $"极略·制衡：弃置 1 枚“忍”标记（当前 {owner.RenMarks}），发动【制衡】",
            });
        }

        if (CanUseWansha(owner))
        {
            options.Add(new PlayOption
            {
                Id = $"skill:{WanshaSkillId}",
                Kind = PlayOptionKind.UseSkill,
                SkillId = WanshaSkillId,
                Label = $"极略·完杀：弃置 1 枚“忍”标记（当前 {owner.RenMarks}），本回合获得【完杀】",
            });
        }
    }

    public override bool HandlesPlayOption(PlayOption option) =>
        option.SkillId is ZhihengSkillId or WanshaSkillId;

    public override Task ExecuteAsync(GameEngine engine, PlayerState owner, CancellationToken cancellationToken) =>
        throw new GameRuleException("极略 requires a specific sub-skill option.");

    public override Task ExecuteAsync(
        GameEngine engine,
        PlayerState owner,
        PlayOption option,
        CancellationToken cancellationToken) =>
        option.SkillId switch
        {
            ZhihengSkillId => ExecuteZhihengAsync(engine, owner, cancellationToken),
            WanshaSkillId => ExecuteWanshaAsync(engine, owner, cancellationToken),
            _ => throw new GameRuleException($"Unknown 极略 sub-skill '{option.SkillId}'."),
        };

    private static bool CanUseZhiheng(PlayerState owner) =>
        owner.RenMarks > 0 &&
        !owner.UsedSkillsThisTurn.Contains(ZhihengSkillId) &&
        !owner.UsedSkillsThisTurn.Contains("制衡") &&
        (owner.Hand.Count > 0 || owner.Equipment.Count > 0);

    private static bool CanUseWansha(PlayerState owner) =>
        owner.RenMarks > 0 &&
        !owner.Skills.Contains("完杀") &&
        !owner.Flags.Contains("极略完杀");

    private static async Task ExecuteZhihengAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken)
    {
        if (owner.UsedSkillsThisTurn.Contains(ZhihengSkillId) || owner.UsedSkillsThisTurn.Contains("制衡"))
        {
            throw new GameRuleException("极略·制衡 may only be used once per play phase.");
        }

        if (owner.RenMarks <= 0)
        {
            return;
        }

        var candidates = owner.Hand.Concat(owner.Equipment.Values).ToArray();
        if (candidates.Length == 0)
        {
            return;
        }

        var selected = await engine.AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = owner.Id,
                Prompt = $"极略·制衡：弃置 1 枚“忍”标记（当前 {owner.RenMarks}），选择要弃置的牌并摸等量的牌",
                CandidateCardIds = candidates,
                MinCount = 1,
                MaxCount = candidates.Length,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count == 0 || owner.RenMarks <= 0)
        {
            return;
        }

        await engine.ExecuteAsync(new ChangeMarkAction(owner.Id, MarkKind.Ren, -1), cancellationToken);

        var handIds = selected.Where(id => owner.Hand.Contains(id)).ToArray();
        var equipIds = selected.Where(id => !handIds.Contains(id)).ToArray();

        if (handIds.Length > 0)
        {
            await engine.ExecuteAsync(MoveCardsAction.DiscardFromHand(owner.Id, handIds), cancellationToken);
        }

        if (equipIds.Length > 0)
        {
            await engine.ExecuteAsync(
                new MoveCardsAction(
                    equipIds,
                    CardZone.Equipment,
                    CardZone.DiscardPile,
                    fromPlayerId: owner.Id,
                    reason: CardMoveReason.Discard),
                cancellationToken);
        }

        owner.UsedSkillsThisTurn.Add(ZhihengSkillId);
        owner.UsedSkillsThisTurn.Add("制衡");
        engine.State.Log.Add(
            $"Player {owner.Id} uses [极略·制衡] (spends 1 [忍] mark, {owner.RenMarks} left), discards {selected.Count} cards and draws {selected.Count}.");
        await engine.ExecuteAsync(new DrawCardsAction(owner.Id, selected.Count, owner.Id), cancellationToken);
    }

    private static async Task ExecuteWanshaAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken)
    {
        if (owner.RenMarks <= 0 || owner.Flags.Contains("极略完杀"))
        {
            return;
        }

        await engine.ExecuteAsync(new ChangeMarkAction(owner.Id, MarkKind.Ren, -1), cancellationToken);
        owner.Flags.Add("极略完杀");
        engine.State.Log.Add(
            $"Player {owner.Id} uses [极略·完杀] (spends 1 [忍] mark, {owner.RenMarks} left) and gains [完杀] this turn.");
    }

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent)
    {
        if (!owner.Alive || owner.RenMarks <= 0)
        {
            return false;
        }

        return gameEvent.Type switch
        {
            GameEventType.Judging =>
                owner.Hand.Count > 0 &&
                gameEvent.CardId is { } cardId &&
                engine.State.ProcessingArea.Contains(cardId),
            GameEventType.Damaged =>
                owner.Id == gameEvent.Target?.Id &&
                gameEvent.Amount >= 1 &&
                engine.State.AlivePlayers.Any(candidate => candidate.Id != owner.Id),
            GameEventType.TrickUsed =>
                ReferenceEquals(gameEvent.Source, owner) &&
                !owner.Skills.Contains("集智") &&
                engine.State.Winner == GameWinner.None,
            _ => false,
        };
    }

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (gameEvent.Type == GameEventType.Judging)
        {
            await TriggerGuicaiAsync(engine, owner, gameEvent, cancellationToken);
        }
        else if (gameEvent.Type == GameEventType.Damaged)
        {
            await TriggerFangzhuAsync(engine, owner, gameEvent, cancellationToken);
        }
        else if (gameEvent.Type == GameEventType.TrickUsed)
        {
            await TriggerJizhiAsync(engine, owner, cancellationToken);
        }
    }

    private static async Task TriggerJizhiAsync(
        GameEngine engine,
        PlayerState owner,
        CancellationToken cancellationToken)
    {
        if (owner.RenMarks <= 0)
        {
            return;
        }

        var use = await engine.AskYesNoAsync(
            owner,
            $"极略·集智：是否弃置 1 枚“忍”标记（当前 {owner.RenMarks}）并摸一张牌？",
            cancellationToken);
        if (!use || owner.RenMarks <= 0)
        {
            return;
        }

        await engine.ExecuteAsync(new ChangeMarkAction(owner.Id, MarkKind.Ren, -1), cancellationToken);
        await engine.ExecuteAsync(new DrawCardsAction(owner.Id, 1), cancellationToken);
        engine.State.Log.Add(
            $"Player {owner.Id} uses [极略·集智] (spends 1 [忍] mark, {owner.RenMarks} left) and draws 1 card.");
    }

    private static async Task TriggerGuicaiAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (owner.RenMarks <= 0 ||
            owner.Hand.Count == 0 ||
            gameEvent.CardId is not { } currentCardId ||
            !engine.State.ProcessingArea.Contains(currentCardId))
        {
            return;
        }

        var judgeInfo = engine.FormatJudgmentCardPrompt(gameEvent);
        var accepted = await engine.AskYesNoAsync(
            owner,
            $"极略·鬼才（{judgeInfo}）：是否弃置 1 枚“忍”标记（当前 {owner.RenMarks}），打出一张手牌代替当前判定牌？",
            cancellationToken);
        if (!accepted ||
            owner.RenMarks <= 0 ||
            owner.Hand.Count == 0 ||
            gameEvent.CardId is not { } latestCardId ||
            !engine.State.ProcessingArea.Contains(latestCardId))
        {
            return;
        }

        var latestInfo = engine.FormatJudgmentCardPrompt(gameEvent);
        var selected = await engine.AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = owner.Id,
                Prompt = $"极略·鬼才（{latestInfo}）：请选择一张手牌代替当前判定牌",
                CandidateCardIds = owner.Hand.ToArray(),
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count != 1)
        {
            return;
        }

        var newCardId = selected[0];
        if (!engine.RemoveCardForJudgmentReplacement(owner, newCardId, allowEquipment: false))
        {
            return;
        }

        owner.RenMarks--;
        engine.State.ProcessingArea.Remove(latestCardId);
        engine.State.DiscardPile.Add(latestCardId);
        engine.State.ProcessingArea.Add(newCardId);
        gameEvent.CardId = newCardId;
        engine.State.PendingJudgmentCardId = newCardId;
        var newCard = engine.State.Card(newCardId);
        engine.State.Log.Add(
            $"Player {owner.Id} uses [极略·鬼才] (spends 1 [忍] mark, {owner.RenMarks} left) and replaces judgment card {latestCardId} with " +
            $"[{Cards.CardCatalog.Get(newCard.DefinitionId).Name}] {newCard.Suit} {newCard.Rank} ({newCardId}).");
    }

    private static async Task TriggerFangzhuAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        for (var point = 1; point <= gameEvent.Amount; point++)
        {
            if (!owner.Alive || owner.RenMarks <= 0 || engine.State.Winner != GameWinner.None)
            {
                break;
            }

            var accepted = await engine.AskYesNoAsync(
                owner,
                $"极略·放逐：是否弃置 1 枚“忍”标记（当前 {owner.RenMarks}），令一名其他角色摸牌并翻面？（第 {point} 点伤害）",
                cancellationToken);
            if (!accepted || owner.RenMarks <= 0)
            {
                continue;
            }

            var targets = engine.State.AlivePlayers
                .Where(candidate => candidate.Id != owner.Id)
                .OrderBy(candidate => candidate.Seat)
                .ToArray();
            if (targets.Length == 0)
            {
                continue;
            }

            var choice = await engine.AskChoiceAsync(
                owner,
                "极略·放逐：选择一名其他角色摸牌并翻面",
                targets.Select(candidate => new DecisionOption(
                    $"target:{candidate.Id}",
                    candidate.Name)).ToArray(),
                cancellationToken);
            if (choice is null || owner.RenMarks <= 0)
            {
                continue;
            }

            owner.RenMarks--;
            var target = engine.State.Player(int.Parse(choice["target:".Length..]));
            var drawCount = Math.Max(0, owner.MaxHp - owner.Hp);
            if (drawCount > 0)
            {
                await engine.DrawCardsAsync(target.Id, drawCount, cancellationToken);
            }

            target.Flags.Add("翻面");
            engine.State.Log.Add(
                $"Player {owner.Id} uses [极略·放逐] (spends 1 [忍] mark, {owner.RenMarks} left) on player {target.Id}: draws {drawCount} card(s) and is flipped face down.");
        }
    }
}
