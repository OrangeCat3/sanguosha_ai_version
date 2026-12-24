using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    private bool HasEquipment(PlayerState player, EquipSlot slot, string definitionId) =>
        player.Equipment.TryGetValue(slot, out var cardId) &&
        State.Card(cardId).DefinitionId == definitionId;

    /// <summary>实际装备的防具；无实体防具时查询虚拟防具规则修正技（如【八阵】视为【八卦阵】）。</summary>
    private string? GetArmorDefinitionId(PlayerState player)
    {
        if (player.Equipment.TryGetValue(EquipSlot.Armor, out var armorCardId))
        {
            return State.Card(armorCardId).DefinitionId;
        }

        return GetVirtualArmorDefinitionId(player);
    }

    /// <summary>八卦阵：需要出闪时可先判定，红色则视为出了一张闪。黑判后仍可再用手牌闪。</summary>
    private async Task<bool> TryActivateBaguaAsync(PlayerState owner, CancellationToken cancellationToken)
    {
        if (GetArmorDefinitionId(owner) != "bagua")
        {
            return false;
        }

        var useBagua = await AskYesNoAsync(
            owner,
            "八卦阵：是否进行判定？若为红色，视为打出一张【闪】。",
            cancellationToken);
        if (!useBagua)
        {
            return false;
        }

        var judgment = await JudgeAsync(owner, cancellationToken, "八卦阵");
        var effectiveSuit = GetEffectiveSuit(owner, judgment.Suit);
        State.Log.Add($"Player {owner.Id} uses 八卦阵 judgment: {effectiveSuit} {judgment.Rank}.");
        DiscardJudgmentCardFromProcessing(owner, judgment.CardId);
        if (effectiveSuit.Color() == CardColor.Red)
        {
            State.Log.Add($"Player {owner.Id}'s 八卦阵 succeeds (red); treated as 闪.");
            return true;
        }

        State.Log.Add($"Player {owner.Id}'s 八卦阵 fails (black).");
        return false;
    }

    /// <summary>Equipment card-intrinsic rules on loss (木牛流马 tucked cards, 白银狮子 heal), without firing AfterCardsMoved.</summary>
    private void HandleEquipmentCardRuleOnLost(PlayerState owner, int cardId, bool preserveMuniuCards = false)
    {
        if (State.Card(cardId).DefinitionId == "muniu" && !preserveMuniuCards && owner.MuniuCards.Count > 0)
        {
            State.DiscardPile.AddRange(owner.MuniuCards);
            State.Log.Add(
                $"Player {owner.Id} loses 木牛流马; {owner.MuniuCards.Count} tucked card(s) go to discard pile.");
            owner.MuniuCards.Clear();
        }

        if (!owner.Alive)
        {
            return;
        }

        if (State.Card(cardId).DefinitionId == "baiyin" && owner.Hp < owner.MaxHp)
        {
            owner.Hp++;
            State.Log.Add($"Player {owner.Id} loses 白银狮子 and recovers 1 HP.");
        }
    }

    /// <summary>白银狮子/木牛流马离场规则，并派发装备失牌事件驱动【枭姬】【屯田】等独立技能。</summary>
    private void OnEquipmentLost(PlayerState owner, int cardId, bool preserveMuniuCards = false)
    {
        HandleEquipmentCardRuleOnLost(owner, cardId, preserveMuniuCards);
        if (!owner.Alive)
        {
            return;
        }

        TriggerSync(new GameEvent
        {
            Type = GameEventType.AfterCardsMoved,
            Source = owner,
            CardIds = [cardId],
            Amount = 1,
            FromZone = CardZone.Equipment,
            ToZone = CardZone.DiscardPile,
            MoveReason = CardMoveReason.Unknown,
        });
    }

    /// <summary>宝物【木牛流马】：出牌阶段限一次，将一张手牌扣置于木牛流马下，然后可将木牛流马移给一名其他角色。</summary>
    private async Task ExecuteMuniuAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (!HasEquipment(player, EquipSlot.Treasure, "muniu") ||
            player.UsedSkillsThisTurn.Contains("木牛流马") ||
            player.Hand.Count == 0 ||
            player.MuniuCards.Count >= 5)
        {
            return;
        }

        var selected = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = player.Id,
                Prompt = "木牛流马：请选择一张手牌扣置于【木牛流马】下（可如手牌般使用或打出）",
                CandidateCardIds = player.Hand.ToArray(),
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count != 1)
        {
            return;
        }

        var tuckedCardId = selected[0];
        if (!RemoveHandCard(player, tuckedCardId))
        {
            return;
        }

        player.MuniuCards.Add(tuckedCardId);
        player.UsedSkillsThisTurn.Add("木牛流马");
        State.Log.Add($"Player {player.Id} tucks card {tuckedCardId} under [木牛流马] ({player.MuniuCards.Count} tucked).");

        var destinations = State.AlivePlayers
            .Where(candidate => candidate.Id != player.Id && !candidate.Equipment.ContainsKey(EquipSlot.Treasure))
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (destinations.Length == 0)
        {
            return;
        }

        var destOptions = destinations
            .Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"移给 {candidate.Name}（手牌 {candidate.Hand.Count}）"))
            .Append(new DecisionOption("keep", "保留在自己装备区"))
            .ToArray();
        var destChoice = await AskChoiceAsync(
            player,
            "木牛流马：是否将【木牛流马】连同其下扣置的牌移动给一名其他角色？",
            destOptions,
            cancellationToken);
        if (destChoice is null || destChoice == "keep" || !destChoice.StartsWith("target:", StringComparison.Ordinal))
        {
            return;
        }

        var target = State.Player(int.Parse(destChoice["target:".Length..]));
        if (!target.Alive || target.Equipment.ContainsKey(EquipSlot.Treasure))
        {
            return;
        }

        if (player.Equipment.Remove(EquipSlot.Treasure, out var muniuCardId))
        {
            var carried = player.MuniuCards.ToArray();
            player.MuniuCards.Clear();
            target.Equipment[EquipSlot.Treasure] = muniuCardId;
            target.MuniuCards.AddRange(carried);
            OnEquipmentLost(player, muniuCardId, preserveMuniuCards: true);
            State.Log.Add(
                $"Player {player.Id} moves [木牛流马] (with {carried.Length} tucked card(s)) to player {target.Id}.");
        }
    }

    /// <summary>雌雄双股剑：对异性角色使用杀时，可令其弃一张手牌或令使用者摸一张牌。</summary>
    private async Task TryCixiongSwordAsync(
        PlayerState source,
        PlayerState target,
        CancellationToken cancellationToken)
    {
        if (!HasEquipment(source, EquipSlot.Weapon, "cixiong") ||
            GeneralCatalog.IsFemale(source.GeneralId) == GeneralCatalog.IsFemale(target.GeneralId))
        {
            return;
        }

        var activate = await AskYesNoAsync(
            source,
            $"雌雄双股剑：是否令 {target.Name} 选择弃置一张手牌或令你摸一张牌？",
            cancellationToken);
        if (!activate)
        {
            return;
        }

        if (target.Hand.Count == 0)
        {
            await DrawCardsAsync(source.Id, 1, cancellationToken);
            return;
        }

        var choice = await AskChoiceAsync(
            target,
            $"雌雄双股剑：弃置一张手牌，或令 {source.Name} 摸一张牌",
            [
                new DecisionOption("discard", "弃置一张手牌"),
                new DecisionOption("draw", $"令 {source.Name} 摸一张牌"),
            ],
            cancellationToken,
            allowCancel: false);
        if (choice is null)
        {
            throw new InvalidDecisionException(target.Id, "雌雄双股剑 requires choosing discard or draw.");
        }

        if (choice == "discard")
        {
            var request = new ChooseCardsRequest
            {
                PlayerId = target.Id,
                Prompt = "雌雄双股剑：请弃置一张手牌",
                CandidateCardIds = target.Hand.ToArray(),
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = false,
            };
            var selected = await AskChooseCardsAsync(request, cancellationToken);
            if (RemoveHandCard(target, selected[0]))
            {
                State.DiscardPile.Add(selected[0]);
            }
        }
        else
        {
            await DrawCardsAsync(source.Id, 1, cancellationToken);
        }
    }

    /// <summary>杀被闪抵消后：青龙偃月刀可再出一张杀；贯石斧可弃两张牌强制生效。</summary>
    private async Task HandleDodgedSlashAsync(
        PlayerState source,
        PlayerState target,
        CardDefinition definition,
        int causingCardId,
        int damageAmount,
        CancellationToken cancellationToken)
    {
        if (!source.Alive || !target.Alive)
        {
            return;
        }

        await TriggerAsync(
            new GameEvent
            {
                Type = GameEventType.SlashDodged,
                Source = source,
                Target = target,
                CardId = causingCardId,
                CardDefinition = definition,
                Amount = damageAmount,
            },
            cancellationToken);
        if (!source.Alive || !target.Alive || State.Winner != GameWinner.None)
        {
            return;
        }

        if (HasEquipment(source, EquipSlot.Weapon, "qinglong"))
        {
            var slashCandidates = GetSlashResponseCandidates(source);
            if (slashCandidates.Length == 0)
            {
                return;
            }

            var request = new ChooseCardsRequest
            {
                PlayerId = source.Id,
                Prompt = $"青龙偃月刀：是否对 {target.Name} 再使用一张【杀】？",
                CandidateCardIds = slashCandidates,
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            };
            var selected = await AskChooseCardsAsync(request, cancellationToken);
            if (selected.Count != 1)
            {
                return;
            }

            var slashCardId = selected[0];
            RemoveHandCard(source, slashCardId);
            State.ProcessingArea.Add(slashCardId);
            var slashDefinition = CardCatalog.Get(State.Card(slashCardId).DefinitionId);
            State.Log.Add(
                $"Player {source.Id} uses 青龙偃月刀 to play another [{slashDefinition.Name}] on player {target.Id}.");
            await ResolveSlashAsync(source, target, slashDefinition, slashCardId, 1, cancellationToken);
            return;
        }

        if (HasEquipment(source, EquipSlot.Weapon, "guanshi"))
        {
            var candidates = source.Hand
                .Concat(source.Equipment.Values)
                .Distinct()
                .ToArray();
            if (candidates.Length < 2)
            {
                return;
            }

            var request = new ChooseCardsRequest
            {
                PlayerId = source.Id,
                Prompt = $"贯石斧：是否弃置两张牌，令此【{definition.Name}】依然造成伤害？",
                CandidateCardIds = candidates,
                MinCount = 2,
                MaxCount = 2,
                AllowCancel = true,
            };
            var selected = await AskChooseCardsAsync(request, cancellationToken);
            if (selected.Count != 2)
            {
                return;
            }

            foreach (var cardId in selected)
            {
                if (RemoveHandCard(source, cardId))
                {
                    State.DiscardPile.Add(cardId);
                    continue;
                }

                foreach (var slot in source.Equipment.Keys.ToArray())
                {
                    if (source.Equipment[slot] != cardId)
                    {
                        continue;
                    }

                    source.Equipment.Remove(slot);
                    OnEquipmentLost(source, cardId);
                    State.DiscardPile.Add(cardId);
                    break;
                }
            }

            State.Log.Add(
                $"Player {source.Id} discards 2 cards for 贯石斧; the [{definition.Name}] still deals damage.");
            await DealDamageAsync(
                source.Id,
                target.Id,
                damageAmount,
                SlashNature(definition.Id),
                cancellationToken,
                causingCardId: causingCardId);
        }
    }

    /// <summary>寒冰剑：防止这次杀伤害，改为依次弃置目标两张牌。返回 true 表示已防止。</summary>
    private async Task<bool> TryHanbingAsync(
        PlayerState source,
        PlayerState target,
        CancellationToken cancellationToken)
    {
        if (!HasEquipment(source, EquipSlot.Weapon, "hanbing") || !HasAnyZoneCards(target))
        {
            return false;
        }

        var use = await AskYesNoAsync(
            source,
            $"寒冰剑：是否防止对 {target.Name} 的伤害，改为依次弃置其两张牌？",
            cancellationToken);
        if (!use)
        {
            return false;
        }

        State.Log.Add($"Player {source.Id} uses 寒冰剑 to prevent damage and discard up to 2 cards from player {target.Id}.");
        for (var i = 0; i < 2; i++)
        {
            if (!target.Alive || !HasAnyZoneCards(target))
            {
                break;
            }

            var selected = await AskTargetCardAsync(source, target, cancellationToken);
            var removedCardId = TakeTargetCard(target, selected);
            State.DiscardPile.Add(removedCardId);
        }

        return true;
    }

    /// <summary>麒麟弓：杀造成伤害后，可弃置目标装备区里的一张坐骑牌。</summary>
    private async Task TryQilinBowAsync(
        PlayerState source,
        PlayerState target,
        CancellationToken cancellationToken)
    {
        if (!HasEquipment(source, EquipSlot.Weapon, "qilin") || !target.Alive)
        {
            return;
        }

        var horses = new List<EquipSlot>();
        if (target.Equipment.ContainsKey(EquipSlot.OffensiveHorse))
        {
            horses.Add(EquipSlot.OffensiveHorse);
        }

        if (target.Equipment.ContainsKey(EquipSlot.DefensiveHorse))
        {
            horses.Add(EquipSlot.DefensiveHorse);
        }

        if (horses.Count == 0)
        {
            return;
        }

        var options = horses.Select(slot => new DecisionOption(
                slot.ToString(),
                slot == EquipSlot.OffensiveHorse ? "弃置进攻坐骑" : "弃置防御坐骑"))
            .ToArray();
        var choice = await AskChoiceAsync(
            source,
            $"麒麟弓：是否弃置 {target.Name} 装备区里的一张坐骑牌？",
            options,
            cancellationToken);
        if (choice is null)
        {
            return;
        }

        var selectedSlot = Enum.Parse<EquipSlot>(choice);
        if (target.Equipment.Remove(selectedSlot, out var horseCardId))
        {
            State.DiscardPile.Add(horseCardId);
            State.Log.Add(
                $"Player {source.Id} uses 麒麟弓 to discard player {target.Id}'s {selectedSlot}.");
        }
    }
}
