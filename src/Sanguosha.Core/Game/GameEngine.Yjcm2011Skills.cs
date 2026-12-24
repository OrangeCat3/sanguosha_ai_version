using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    /// <summary>曹植·酒诗（濒死自救）：正面朝上时可翻面视为使用【酒】回复 1 点体力。</summary>
    internal async Task<bool> TryJiushiDyingSaveAsync(PlayerState dying, CancellationToken cancellationToken)
    {
        if (!dying.Alive || !dying.Skills.Contains("酒诗") || dying.Flags.Contains("翻面"))
        {
            return false;
        }

        var use = await AskYesNoAsync(
            dying,
            "酒诗：是否将武将牌翻面，视为使用一张【酒】回复 1 点体力？",
            cancellationToken);
        if (!use)
        {
            return false;
        }

        dying.Flags.Add("翻面");
        dying.Hp += 1;
        State.Log.Add($"Player {dying.Id} uses [酒诗] while dying, flips face down, and recovers 1 HP (HP {dying.Hp}).");
        return true;
    }

    /// <summary>曹植·酒诗（受伤翻回）：背面朝上受到伤害后，可将武将牌翻回正面。</summary>
    internal async Task TryJiushiFlipBackAsync(PlayerState target, CancellationToken cancellationToken)
    {
        if (!target.Alive || !target.Skills.Contains("酒诗") || !target.Flags.Contains("翻面"))
        {
            return;
        }

        var flipBack = await AskYesNoAsync(
            target,
            "酒诗：你处于背面朝上状态并受到了伤害，是否将武将牌翻回正面？",
            cancellationToken);
        if (!flipBack)
        {
            return;
        }

        target.Flags.Remove("翻面");
        State.Log.Add($"Player {target.Id} uses [酒诗] and flips face up after taking damage.");
    }

    /// <summary>徐庶·举荐：回合结束阶段可弃一张非基本牌，令一名其他角色摸两张牌、回复 1 点体力或重置武将牌。</summary>
    internal async Task TryUseJujianAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (!player.Alive || !player.Skills.Contains("举荐"))
        {
            return;
        }

        var nonBasicCards = player.Hand
            .Where(cardId => CardCatalog.Get(State.Card(cardId).DefinitionId).Category != CardCategory.Basic)
            .Concat(player.Equipment.Values)
            .ToArray();
        var targets = State.AlivePlayers
            .Where(candidate => candidate.Id != player.Id)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (nonBasicCards.Length == 0 || targets.Length == 0)
        {
            return;
        }

        var selected = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = player.Id,
                Prompt = "举荐：是否弃置一张非基本牌，令一名其他角色摸两张牌、回复 1 点体力或重置武将牌？",
                CandidateCardIds = nonBasicCards,
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count != 1)
        {
            return;
        }

        var targetChoice = await AskChoiceAsync(
            player,
            "举荐：选择一名其他角色",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}，手牌 {candidate.Hand.Count}）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var costCardId = selected[0];
        if (player.Hand.Contains(costCardId))
        {
            DiscardFromHand(player.Id, costCardId);
        }
        else
        {
            await ExecuteAsync(
                MoveCardsAction.MoveToZone(
                    [costCardId],
                    fromZone: CardZone.Equipment,
                    toZone: CardZone.DiscardPile,
                    fromPlayerId: player.Id,
                    reason: CardMoveReason.Discard),
                cancellationToken);
        }

        var target = State.Player(int.Parse(targetChoice["target:".Length..]));
        var modeOptions = new List<DecisionOption>
        {
            new("draw", "摸两张牌"),
        };
        if (target.Hp < target.MaxHp)
        {
            modeOptions.Add(new DecisionOption("heal", "回复 1 点体力"));
        }

        if (target.IsChained || target.Flags.Contains("翻面"))
        {
            modeOptions.Add(new DecisionOption("reset", "重置武将牌并翻回正面"));
        }

        var modeChoice = await AskChoiceAsync(
            target,
            $"举荐：{player.Name} 对你发动【举荐】，请选择一项",
            modeOptions,
            cancellationToken,
            allowCancel: false);
        switch (modeChoice)
        {
            case "heal" when target.Hp < target.MaxHp:
                target.Hp++;
                State.Log.Add($"Player {player.Id} uses [举荐] on player {target.Id}: target recovers 1 HP.");
                await TryEnyuanHealRewardAsync(target, player, cancellationToken);
                break;
            case "reset":
                target.IsChained = false;
                target.Flags.Remove("翻面");
                State.Log.Add($"Player {player.Id} uses [举荐] on player {target.Id}: target resets general card.");
                break;
            default:
                await DrawCardsAsync(target.Id, 2, cancellationToken);
                State.Log.Add($"Player {player.Id} uses [举荐] on player {target.Id}: target draws 2 cards.");
                break;
        }
    }

    /// <summary>马谡·心战：出牌阶段限一次，手牌数大于体力上限时观看牌堆顶 3 张牌，获得其中红桃牌，其余放回牌堆顶。</summary>
    internal async Task ExecuteXinzhanAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.UsedSkillsThisTurn.Contains("心战") || player.Hand.Count <= player.MaxHp)
        {
            return;
        }

        player.UsedSkillsThisTurn.Add("心战");
        var inspected = await ExecuteAsync(
            TakeFromDrawPileAction.RevealTop(3, sourceId: player.Id),
            cancellationToken);

        var hearts = inspected.Where(cardId => State.Card(cardId).Suit == Suit.Heart).ToArray();
        var taken = new HashSet<int>();
        if (hearts.Length > 0)
        {
            var chosen = await AskChooseCardsAsync(
                new ChooseCardsRequest
                {
                    PlayerId = player.Id,
                    Prompt = $"心战：牌堆顶 3 张牌中有 {hearts.Length} 张红桃牌，请选择要获得的红桃牌",
                    CandidateCardIds = hearts,
                    MinCount = 0,
                    MaxCount = hearts.Length,
                    AllowCancel = true,
                },
                cancellationToken);
            foreach (var cardId in chosen)
            {
                taken.Add(cardId);
                player.Hand.Add(cardId);
            }
        }

        var remaining = inspected.Where(cardId => !taken.Contains(cardId)).ToList();
        for (var i = remaining.Count - 1; i >= 0; i--)
        {
            State.DrawPile.Insert(0, remaining[i]);
        }

        State.Log.Add(
            $"Player {player.Id} uses [心战], inspects {inspected.Count} cards and obtains {taken.Count} heart card(s).");
    }

    /// <summary>法正·恩怨（恩）：其他角色令你回复 1 点体力后，可令其摸一张牌。</summary>
    internal async Task TryEnyuanHealRewardAsync(
        PlayerState healed,
        PlayerState? healer,
        CancellationToken cancellationToken)
    {
        if (!healed.Alive ||
            !healed.Skills.Contains("恩怨") ||
            healer is not { Alive: true } ||
            healer.Id == healed.Id ||
            State.Winner != GameWinner.None)
        {
            return;
        }

        var reward = await AskYesNoAsync(
            healed,
            $"恩怨：{healer.Name} 令你回复了体力，是否令其摸一张牌？",
            cancellationToken);
        if (!reward)
        {
            return;
        }

        await DrawCardsAsync(healer.Id, 1, cancellationToken);
        State.Log.Add($"Player {healed.Id} uses [恩怨] and lets player {healer.Id} draw 1 card.");
    }

    /// <summary>法正·眩惑：出牌阶段限一次，交一张红桃手牌给一名其他角色，获得其一张牌并可将此牌交给另一名角色。</summary>
    internal async Task ExecuteXuanhuoAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.UsedSkillsThisTurn.Contains("眩惑"))
        {
            return;
        }

        var hearts = player.Hand.Where(cardId => State.Card(cardId).Suit == Suit.Heart).ToArray();
        var targets = State.AlivePlayers
            .Where(candidate => candidate.Id != player.Id)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (hearts.Length == 0 || targets.Length == 0)
        {
            return;
        }

        var selected = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = player.Id,
                Prompt = "眩惑：请选择一张红桃手牌交给一名其他角色",
                CandidateCardIds = hearts,
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count != 1)
        {
            return;
        }

        var targetChoice = await AskChoiceAsync(
            player,
            "眩惑：选择接受红桃牌的其他角色",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（手牌 {candidate.Hand.Count}，装备 {candidate.Equipment.Count}）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var target = State.Player(int.Parse(targetChoice["target:".Length..]));
        var givenId = selected[0];
        if (!RemoveHandCard(player, givenId))
        {
            return;
        }

        target.Hand.Add(givenId);
        player.UsedSkillsThisTurn.Add("眩惑");
        State.Log.Add($"Player {player.Id} uses [眩惑] and gives heart card {givenId} to player {target.Id}.");

        if (!HasAnyZoneCards(target))
        {
            return;
        }

        var chosen = await AskTargetCardAsync(player, target, cancellationToken);
        var stolenCardId = TakeTargetCard(target, chosen);

        var passTargets = State.AlivePlayers
            .Where(candidate => candidate.Id != target.Id)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        var passChoice = await AskChoiceAsync(
            player,
            $"眩惑：你获得了【{CardCatalog.Get(State.Card(stolenCardId).DefinitionId).Name}】，将其交给哪名角色？（含自己）",
            passTargets.Select(candidate => new DecisionOption(
                $"dest:{candidate.Id}",
                candidate.Id == player.Id ? $"{candidate.Name}（自己保留）" : candidate.Name)).ToArray(),
            cancellationToken,
            allowCancel: false);
        var destId = passChoice is not null && passChoice.StartsWith("dest:", StringComparison.Ordinal)
            ? int.Parse(passChoice["dest:".Length..])
            : player.Id;
        State.Player(destId).Hand.Add(stolenCardId);
        State.Log.Add($"Player {player.Id} takes card {stolenCardId} from player {target.Id} via [眩惑] and gives it to player {destId}.");
    }

    /// <summary>凌统·旋风：失去装备或弃牌阶段弃至少两张牌后，可依次弃置至多两名其他角色共计至多两张牌。</summary>
    internal async Task TryXuanfengAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (!player.Alive || !player.Skills.Contains("旋风") || State.Winner != GameWinner.None)
        {
            return;
        }

        for (var step = 1; step <= 2; step++)
        {
            var targets = State.AlivePlayers
                .Where(candidate => candidate.Id != player.Id && (candidate.Hand.Count > 0 || candidate.Equipment.Count > 0))
                .OrderBy(candidate => candidate.Seat)
                .ToArray();
            if (targets.Length == 0)
            {
                break;
            }

            var targetChoice = await AskChoiceAsync(
                player,
                $"旋风：是否弃置一名其他角色的一张牌？（第 {step}/2 张）",
                targets.Select(candidate => new DecisionOption(
                    $"target:{candidate.Id}",
                    $"{candidate.Name}（手牌 {candidate.Hand.Count}，装备 {candidate.Equipment.Count}）")).ToArray(),
                cancellationToken);
            if (targetChoice is null)
            {
                break;
            }

            var target = State.Player(int.Parse(targetChoice["target:".Length..]));
            if (target.Hand.Count == 0 && target.Equipment.Count == 0)
            {
                continue;
            }

            var chosen = await AskTargetHandOrEquipAsync(player, target, cancellationToken);
            var fromZone = chosen.Zone == TargetCardZone.Hand ? CardZone.Hand : CardZone.Equipment;
            var discardedId = chosen.Zone == TargetCardZone.Hand
                ? target.Hand[chosen.Index]
                : chosen.CardId!.Value;
            await ExecuteAsync(
                MoveCardsAction.MoveToZone(
                    [discardedId],
                    fromZone: fromZone,
                    toZone: CardZone.DiscardPile,
                    fromPlayerId: target.Id,
                    reason: CardMoveReason.Discard),
                cancellationToken);

            State.Log.Add($"Player {player.Id} uses [旋风] ({step}/2) and discards card {discardedId} from player {target.Id}.");
        }
    }

    private async Task<TargetCardOption> AskTargetHandOrEquipAsync(
        PlayerState chooser,
        PlayerState target,
        CancellationToken cancellationToken)
    {
        var options = new List<TargetCardOption>();
        for (var i = 0; i < target.Hand.Count; i++)
        {
            options.Add(new TargetCardOption
            {
                Id = $"hand:{i}",
                Zone = TargetCardZone.Hand,
                Index = i,
                Label = $"手牌 {i + 1}",
            });
        }

        foreach (var (slot, cardId) in target.Equipment.OrderBy(pair => pair.Key))
        {
            options.Add(new TargetCardOption
            {
                Id = $"equipment:{slot}",
                Zone = TargetCardZone.Equipment,
                EquipSlot = slot,
                CardId = cardId,
                Label = $"装备区【{CardCatalog.Get(State.Card(cardId).DefinitionId).Name}】",
            });
        }

        var request = new ChooseTargetCardRequest
        {
            PlayerId = chooser.Id,
            Prompt = $"旋风：请选择要弃置 {target.Name} 的一张牌",
            TargetPlayerId = target.Id,
            Options = options,
        };
        var decision = await _agents[chooser.Id].DecideAsync(request, cancellationToken);
        if (decision.Canceled || string.IsNullOrEmpty(decision.OptionId))
        {
            throw new InvalidDecisionException(chooser.Id, "A target-card choice is required.");
        }

        return options.FirstOrDefault(option => option.Id == decision.OptionId)
            ?? throw new InvalidDecisionException(chooser.Id, $"Option '{decision.OptionId}' was not offered.");
    }

    /// <summary>吴国太·甘露：出牌阶段限一次，选择两名角色交换其装备区所有牌（装备数差 ≤ 已损失体力值）。</summary>
    internal async Task ExecuteGanluAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.UsedSkillsThisTurn.Contains("甘露"))
        {
            return;
        }

        var maxDiff = Math.Max(0, player.MaxHp - player.Hp);
        var alive = State.AlivePlayers.OrderBy(candidate => candidate.Seat).ToArray();
        var validFirst = alive
            .Where(first => alive.Any(second =>
                second.Id != first.Id &&
                (first.Equipment.Count > 0 || second.Equipment.Count > 0) &&
                Math.Abs(first.Equipment.Count - second.Equipment.Count) <= maxDiff))
            .ToArray();
        if (validFirst.Length == 0)
        {
            return;
        }

        var firstChoice = await AskChoiceAsync(
            player,
            $"甘露：选择第一名交换装备的角色（允许装备数差 ≤ {maxDiff}）",
            validFirst.Select(candidate => new DecisionOption(
                $"first:{candidate.Id}",
                $"{candidate.Name}（装备 {candidate.Equipment.Count}）")).ToArray(),
            cancellationToken);
        if (firstChoice is null)
        {
            return;
        }

        var first = State.Player(int.Parse(firstChoice["first:".Length..]));
        var validSecond = alive
            .Where(second =>
                second.Id != first.Id &&
                (first.Equipment.Count > 0 || second.Equipment.Count > 0) &&
                Math.Abs(first.Equipment.Count - second.Equipment.Count) <= maxDiff)
            .ToArray();
        if (validSecond.Length == 0)
        {
            return;
        }

        var secondChoice = await AskChoiceAsync(
            player,
            $"甘露：选择与 {first.Name} 交换装备的第二名角色",
            validSecond.Select(candidate => new DecisionOption(
                $"second:{candidate.Id}",
                $"{candidate.Name}（装备 {candidate.Equipment.Count}）")).ToArray(),
            cancellationToken);
        if (secondChoice is null)
        {
            return;
        }

        var second = State.Player(int.Parse(secondChoice["second:".Length..]));
        var firstEquip = first.Equipment.ToDictionary(pair => pair.Key, pair => pair.Value);
        var secondEquip = second.Equipment.ToDictionary(pair => pair.Key, pair => pair.Value);
        var firstMuniu = first.MuniuCards.ToArray();
        var secondMuniu = second.MuniuCards.ToArray();

        first.Equipment.Clear();
        second.Equipment.Clear();
        first.MuniuCards.Clear();
        second.MuniuCards.Clear();

        foreach (var (slot, cardId) in secondEquip)
        {
            first.Equipment[slot] = cardId;
        }

        foreach (var (slot, cardId) in firstEquip)
        {
            second.Equipment[slot] = cardId;
        }

        first.MuniuCards.AddRange(secondMuniu);
        second.MuniuCards.AddRange(firstMuniu);

        foreach (var cardId in firstEquip.Values)
        {
            OnEquipmentLost(first, cardId, preserveMuniuCards: true);
        }

        foreach (var cardId in secondEquip.Values)
        {
            OnEquipmentLost(second, cardId, preserveMuniuCards: true);
        }

        player.UsedSkillsThisTurn.Add("甘露");
        State.Log.Add($"Player {player.Id} uses [甘露] and swaps equipment between player {first.Id} and player {second.Id}.");
    }

    /// <summary>吴国太·补益：一名角色进入濒死状态时，可展示其一张手牌，若为非基本牌则弃置之并令其回复 1 点体力。</summary>
    internal async Task TryBuyiForOwnerAsync(
        PlayerState wuguotai,
        PlayerState dying,
        CancellationToken cancellationToken)
    {
        if (!wuguotai.Alive || !dying.Alive || dying.Hp > 0 || dying.Hand.Count == 0)
        {
            return;
        }

        var use = await AskYesNoAsync(
            wuguotai,
            $"补益：{dying.Name} 处于濒死状态，是否展示其一张手牌？若为非基本牌则弃置并令其回复 1 点体力。",
            cancellationToken);
        if (!use || !dying.Alive || dying.Hp > 0 || dying.Hand.Count == 0)
        {
            return;
        }

        var cardId = dying.Hand[State.Random.NextInt(dying.Hand.Count)];
        var card = State.Card(cardId);
        var def = CardCatalog.Get(card.DefinitionId);
        State.Log.Add($"Player {wuguotai.Id} uses [补益] and reveals card {cardId} ({def.Name}) of player {dying.Id}.");
        if (def.Category != CardCategory.Basic)
        {
            DiscardFromHand(dying.Id, cardId);
            dying.Hp += 1;
            State.Log.Add($"Player {dying.Id} discards non-basic [{def.Name}] and recovers 1 HP via [补益] (HP {dying.Hp}).");
            await TryEnyuanHealRewardAsync(dying, wuguotai, cancellationToken);
        }
    }

    /// <summary>高顺·陷阵：出牌阶段限一次，与一名角色拼点；赢则本回合无视其防具、对其出杀无距离和次数限制；没赢则本回合不能出杀。</summary>
    internal async Task ExecuteXianzhenAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.UsedSkillsThisTurn.Contains("陷阵") || player.Hand.Count == 0)
        {
            return;
        }

        var targets = State.AlivePlayers
            .Where(candidate => candidate.Id != player.Id && candidate.Hand.Count > 0)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        var targetChoice = await AskChoiceAsync(
            player,
            "陷阵：选择一名有手牌的角色进行拼点",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（手牌 {candidate.Hand.Count}，体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var target = State.Player(int.Parse(targetChoice["target:".Length..]));
        var won = await PindianAsync(player, target, cancellationToken);
        if (won is null)
        {
            return;
        }

        player.UsedSkillsThisTurn.Add("陷阵");
        if (won == true)
        {
            player.XianzhenTargetId = target.Id;
            State.Log.Add($"Player {player.Id} wins [陷阵] against player {target.Id}: ignores armor and unlimited 杀 distance/count on them this turn.");
        }
        else
        {
            player.Flags.Add("陷阵败");
            State.Log.Add($"Player {player.Id} loses [陷阵] against player {target.Id}: cannot use 杀 this turn.");
        }
    }

    /// <summary>陈宫·明策：出牌阶段限一次，交一张装备牌或【杀】给一名其他角色，其选择对指定角色视为出【杀】或摸一张牌。</summary>
    internal async Task ExecuteMingceAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.UsedSkillsThisTurn.Contains("明策"))
        {
            return;
        }

        var candidates = player.Hand
            .Where(cardId =>
            {
                var def = CardCatalog.Get(State.Card(cardId).DefinitionId);
                return IsSlashDefinition(def.Id) || def.Category == CardCategory.Equipment;
            })
            .Concat(player.Equipment.Values)
            .ToArray();
        var targets = State.AlivePlayers
            .Where(candidate => candidate.Id != player.Id)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (candidates.Length == 0 || targets.Length == 0)
        {
            return;
        }

        var selected = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = player.Id,
                Prompt = "明策：请选择一张【杀】或装备牌交给一名其他角色",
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

        var allyChoice = await AskChoiceAsync(
            player,
            "明策：选择接受该牌的其他角色",
            targets.Select(candidate => new DecisionOption(
                $"ally:{candidate.Id}",
                $"{candidate.Name}（手牌 {candidate.Hand.Count}，体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (allyChoice is null)
        {
            return;
        }

        var ally = State.Player(int.Parse(allyChoice["ally:".Length..]));
        var givenCardId = selected[0];
        if (player.Hand.Contains(givenCardId))
        {
            RemoveHandCard(player, givenCardId);
        }
        else
        {
            var slot = player.Equipment.First(pair => pair.Value == givenCardId).Key;
            player.Equipment.Remove(slot);
            OnEquipmentLost(player, givenCardId);
        }

        ally.Hand.Add(givenCardId);
        player.UsedSkillsThisTurn.Add("明策");
        State.Log.Add($"Player {player.Id} uses [明策] and gives card {givenCardId} to player {ally.Id}.");

        var allyRange = DistanceCalculator.AttackRange(State, ally.Id);
        var attackable = State.AlivePlayers
            .Where(candidate =>
                candidate.Id != ally.Id &&
                !IsKongchengProtected(candidate) &&
                DistanceCalculator.Distance(State, ally.Id, candidate.Id) <= allyRange)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();

        if (attackable.Length == 0)
        {
            await DrawCardsAsync(ally.Id, 1, cancellationToken);
            State.Log.Add($"Player {ally.Id} draws 1 card from [明策] (no slash targets in range).");
            return;
        }

        var victimChoice = await AskChoiceAsync(
            player,
            $"明策：指定 {ally.Name} 攻击范围内的一名角色作为视为出【杀】的目标",
            attackable.Select(candidate => new DecisionOption(
                $"victim:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken,
            allowCancel: false);
        var victim = State.Player(int.Parse(victimChoice!["victim:".Length..]));

        var allyAction = await AskChoiceAsync(
            ally,
            $"明策：选择视为对 {victim.Name} 使用一张【杀】，或者摸一张牌",
            [
                new DecisionOption("slash", $"视为对 {victim.Name} 使用【杀】"),
                new DecisionOption("draw", "摸一张牌"),
            ],
            cancellationToken,
            allowCancel: false);

        if (allyAction == "slash" && victim.Alive)
        {
            State.Log.Add($"Player {ally.Id} chooses to treat a virtual [杀] on player {victim.Id} via [明策].");
            await ResolveSlashAsync(ally, victim, CardCatalog.Get("sha"), -1, 1, cancellationToken);
            DiscardProcessingArea();
        }
        else
        {
            await DrawCardsAsync(ally.Id, 1, cancellationToken);
            State.Log.Add($"Player {ally.Id} chooses to draw 1 card via [明策].");
        }
    }
}
