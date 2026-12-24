using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    private const string EndPhaseOptionId = "__end__";

    internal static bool IsSlashDefinition(string definitionId) =>
        definitionId is "sha" or "huosha" or "leisha";

    private static bool IsPeachDefinition(string definitionId) => definitionId == "tao";

    private static DamageNature SlashNature(string definitionId) => definitionId switch
    {
        "huosha" => DamageNature.Fire,
        "leisha" => DamageNature.Thunder,
        _ => DamageNature.Normal,
    };

    private async Task RunPlayPhaseAsync(PlayerState player, CancellationToken cancellationToken)
    {
        State.ShaUsesThisPlayPhase = 0;

        while (player.Alive && State.Winner == GameWinner.None)
        {
            var options = BuildPlayOptions(player);
            options.Add(new PlayOption
            {
                Id = EndPhaseOptionId,
                Kind = PlayOptionKind.EndPhase,
                Label = "结束出牌阶段",
            });

            var request = new PlayPhaseRequest
            {
                PlayerId = player.Id,
                Prompt = "出牌阶段：请选择一个合法行动",
                Options = options,
            };
            var decision = await _agents[player.Id].DecideAsync(request, cancellationToken);
            if (decision.Canceled || string.IsNullOrEmpty(decision.OptionId))
            {
                throw new InvalidDecisionException(player.Id, "A play-phase decision must choose an offered option id.");
            }

            var option = options.FirstOrDefault(candidate => candidate.Id == decision.OptionId)
                ?? throw new InvalidDecisionException(player.Id, $"Option '{decision.OptionId}' was not offered.");

            if (option.Kind == PlayOptionKind.EndPhase)
            {
                return;
            }

            if (option.Kind == PlayOptionKind.UseSkill)
            {
                await ExecuteActiveSkillAsync(player, option, cancellationToken);
                if (player.Flags.Remove("放权发动"))
                {
                    return;
                }

                continue;
            }

            if (option.Kind != PlayOptionKind.UseCard)
            {
                throw new GameRuleException($"Play option kind {option.Kind} is not implemented yet.");
            }

            await ExecuteCardPlayAsync(player, option, cancellationToken);
        }
    }

    private List<PlayOption> BuildPlayOptions(PlayerState player)
    {
        var options = new List<PlayOption>();

        foreach (var cardId in GetUsableHandAndMuniuCards(player).ToArray())
        {
            var definition = CardCatalog.Get(GetEffectiveCardDefinitionId(player, State.Card(cardId)));

            if (IsSlashDefinition(definition.Id))
            {
                var canUseNormalSlash = CanUseSlashInPlayPhase(player);
                var xianzhenTargetId = player.XianzhenTargetId;
                if (!canUseNormalSlash && xianzhenTargetId is null)
                {
                    continue;
                }

                var attackRange = DistanceCalculator.AttackRange(State, player.Id);
                if (player.Flags.Contains("天义胜") ||
                    IgnoresSlashDistance(player, State.Card(cardId)))
                {
                    attackRange = int.MaxValue;
                }

                var slashTargets = State.AlivePlayers
                    .Where(t => t.Id != player.Id &&
                                !IsKongchengProtected(t) &&
                                !t.Flags.Contains("智迟") &&
                                ((xianzhenTargetId == t.Id) ||
                                 (canUseNormalSlash && DistanceCalculator.Distance(State, player.Id, t.Id) <= attackRange)))
                    .OrderBy(t => t.Seat)
                    .ToArray();
                var convertToFire = definition.Id == "sha" &&
                                    HasEquipment(player, EquipSlot.Weapon, "zhuque");
                foreach (var target in slashTargets)
                {
                    options.Add(CreateCardOption(
                        cardId,
                        definition,
                        [target.Id],
                        $"对 {target.Name} 使用【{definition.Name}】"));
                    if (convertToFire)
                    {
                        options.Add(CreateCardOption(
                            cardId,
                            CardCatalog.Get("huosha"),
                            [target.Id],
                            $"将【杀】当【火杀】对 {target.Name} 使用",
                            variant: "fire"));
                    }
                }

                if (HasEquipment(player, EquipSlot.Weapon, "fangtian") && player.Hand.Count == 1)
                {
                    for (var i = 0; i < slashTargets.Length; i++)
                    {
                        for (var j = i + 1; j < slashTargets.Length; j++)
                        {
                            options.Add(CreateCardOption(
                                cardId,
                                definition,
                                [slashTargets[i].Id, slashTargets[j].Id],
                                $"方天画戟：对 {slashTargets[i].Name}、{slashTargets[j].Name} 使用【{definition.Name}】"));
                            for (var k = j + 1; k < slashTargets.Length; k++)
                            {
                                options.Add(CreateCardOption(
                                    cardId,
                                    definition,
                                    [slashTargets[i].Id, slashTargets[j].Id, slashTargets[k].Id],
                                    $"方天画戟：对 {slashTargets[i].Name}、{slashTargets[j].Name}、{slashTargets[k].Name} 使用【{definition.Name}】"));
                            }
                        }
                    }
                }
                else if (player.Flags.Contains("天义胜") && slashTargets.Length >= 2)
                {
                    for (var i = 0; i < slashTargets.Length; i++)
                    {
                        for (var j = i + 1; j < slashTargets.Length; j++)
                        {
                            options.Add(CreateCardOption(
                                cardId,
                                definition,
                                [slashTargets[i].Id, slashTargets[j].Id],
                                $"天义：对 {slashTargets[i].Name}、{slashTargets[j].Name} 使用【{definition.Name}】"));
                        }
                    }
                }

            }

            switch (definition.Id)
            {
                case "tao" when player.Hp < player.MaxHp:
                    options.Add(CreateCardOption(cardId, definition, [], "使用【桃】"));
                    break;
                case "wuzhong":
                    options.Add(CreateCardOption(cardId, definition, [], "使用【无中生有】"));
                    break;
                case "wanjian":
                    options.Add(CreateCardOption(cardId, definition, [], "使用【万箭齐发】"));
                    break;
                case "nanman":
                    options.Add(CreateCardOption(cardId, definition, [], "使用【南蛮入侵】"));
                    break;
                case "taoyuan":
                    options.Add(CreateCardOption(cardId, definition, [], "使用【桃园结义】"));
                    break;
                case "wugu":
                    options.Add(CreateCardOption(cardId, definition, [], "使用【五谷丰登】"));
                    break;
                case "jiu" when !player.UsedJiuThisTurn:
                    options.Add(CreateCardOption(cardId, definition, [], "使用【酒】"));
                    break;
                case "juedou":
                    foreach (var target in State.AlivePlayers
                                 .Where(t => t.Id != player.Id && !IsKongchengProtected(t))
                                 .OrderBy(t => t.Seat))
                    {
                        options.Add(CreateCardOption(
                            cardId,
                            definition,
                            [target.Id],
                            $"对 {target.Name} 使用【决斗】"));
                    }

                    break;
                case "guohe":
                    foreach (var target in State.AlivePlayers
                                 .Where(t => t.Id != player.Id && HasAnyZoneCards(t))
                                 .OrderBy(t => t.Seat))
                    {
                        options.Add(CreateCardOption(
                            cardId,
                            definition,
                            [target.Id],
                            $"对 {target.Name} 使用【过河拆桥】"));
                    }

                    break;
                case "shunshou":
                    foreach (var target in State.AlivePlayers
                                 .Where(t => t.Id != player.Id &&
                                             !IsTargetProhibited(t, player, definition, State.Card(cardId).Suit) &&
                                             HasAnyZoneCards(t) &&
                                             (IgnoresTrickDistance(player) ||
                                              DistanceCalculator.Distance(State, player.Id, t.Id) <= 1))
                                 .OrderBy(t => t.Seat))
                    {
                        options.Add(CreateCardOption(
                            cardId,
                            definition,
                            [target.Id],
                            $"对 {target.Name} 使用【顺手牵羊】"));
                    }

                    break;
                case "lebu":
                    foreach (var target in State.AlivePlayers
                                 .Where(t => t.Id != player.Id &&
                                             !IsTargetProhibited(t, player, definition, State.Card(cardId).Suit) &&
                                             !HasDelayedTrick(t, "lebu"))
                                 .OrderBy(t => t.Seat))
                    {
                        options.Add(CreateCardOption(
                            cardId,
                            definition,
                            [target.Id],
                            $"对 {target.Name} 使用【乐不思蜀】"));
                    }

                    break;
                case "bingliang":
                    foreach (var target in State.AlivePlayers
                                 .Where(t => t.Id != player.Id &&
                                             !HasDelayedTrick(t, "bingliang") &&
                                             (IgnoresTrickDistance(player) ||
                                              DistanceCalculator.Distance(State, player.Id, t.Id) <= 1))
                                 .OrderBy(t => t.Seat))
                    {
                        options.Add(CreateCardOption(
                            cardId,
                            definition,
                            [target.Id],
                            $"对 {target.Name} 使用【兵粮寸断】"));
                    }

                    break;
                case "shandian" when !HasDelayedTrick(player, "shandian"):
                    options.Add(CreateCardOption(cardId, definition, [], "使用【闪电】"));
                    break;
                case "tiesuo":
                {
                    options.Add(CreateCardOption(cardId, definition, [], "重铸【铁索连环】"));
                    var candidates = State.AlivePlayers.OrderBy(candidate => candidate.Seat).ToArray();
                    for (var i = 0; i < candidates.Length; i++)
                    {
                        options.Add(CreateCardOption(
                            cardId,
                            definition,
                            [candidates[i].Id],
                            $"对 {candidates[i].Name} 使用【铁索连环】"));
                        for (var j = i + 1; j < candidates.Length; j++)
                        {
                            options.Add(CreateCardOption(
                                cardId,
                                definition,
                                [candidates[i].Id, candidates[j].Id],
                                $"对 {candidates[i].Name}、{candidates[j].Name} 使用【铁索连环】"));
                        }
                    }

                    break;
                }
                case "huogong":
                    foreach (var target in State.AlivePlayers
                                 .Where(candidate => candidate.Hand.Count > 0)
                                 .OrderBy(candidate => candidate.Seat))
                    {
                        options.Add(CreateCardOption(
                            cardId,
                            definition,
                            [target.Id],
                            $"对 {target.Name} 使用【火攻】"));
                    }

                    break;
                case "jiedao":
                    foreach (var holder in State.AlivePlayers
                                 .Where(candidate =>
                                     candidate.Id != player.Id &&
                                     candidate.Equipment.ContainsKey(EquipSlot.Weapon))
                                 .OrderBy(candidate => candidate.Seat))
                    {
                        var attackRange = DistanceCalculator.AttackRange(State, holder.Id);
                        foreach (var target in State.AlivePlayers
                                     .Where(candidate =>
                                         candidate.Id != holder.Id &&
                                         !IsKongchengProtected(candidate) &&
                                         DistanceCalculator.Distance(State, holder.Id, candidate.Id) <= attackRange)
                                     .OrderBy(candidate => candidate.Seat))
                        {
                            options.Add(CreateCardOption(
                                cardId,
                                definition,
                                [holder.Id, target.Id],
                                $"令 {holder.Name} 对 {target.Name} 使用【杀】"));
                        }
                    }

                    break;
                default:
                    if (definition.Category == CardCategory.Equipment)
                    {
                        options.Add(CreateCardOption(cardId, definition, [], $"装备【{definition.Name}】"));
                    }

                    break;
            }

            var physicalCard = State.Card(cardId);
            foreach (var viewAs in GetViewAsSkills(player))
            {
                viewAs.AddPlayPhaseOptions(this, options, player, cardId, physicalCard, definition);
            }
        }

        foreach (var viewAs in GetViewAsSkills(player))
        {
            viewAs.AddMultiCardPlayPhaseOptions(this, options, player);
        }

        if (HasEquipment(player, EquipSlot.Weapon, "zhangba") &&
            CanUseSlashInPlayPhase(player) &&
            player.Hand.Count >= 2)
        {
            var attackRange = DistanceCalculator.AttackRange(State, player.Id);
            var targets = State.AlivePlayers
                .Where(target => target.Id != player.Id &&
                                 !IsKongchengProtected(target) &&
                                 DistanceCalculator.Distance(State, player.Id, target.Id) <= attackRange)
                .OrderBy(target => target.Seat)
                .ToArray();
            var hand = player.Hand.ToArray();
            var slashDefinition = CardCatalog.Get("sha");
            for (var i = 0; i < hand.Length; i++)
            {
                for (var j = i + 1; j < hand.Length; j++)
                {
                    foreach (var target in targets)
                    {
                        options.Add(CreateCardOption(
                            hand[i],
                            slashDefinition,
                            [target.Id],
                            $"丈八蛇矛：将两张手牌当【杀】对 {target.Name} 使用",
                            variant: "zhangba",
                            extraCardIds: [hand[j]]));
                    }
                }
            }
        }

        options.RemoveAll(option => IsMuwuForbiddenOption(option));
        AddActiveSkillOptions(options, player);
        return options;
    }

    private string ResolvePlayOptionDefinitionId(
        PlayerState user,
        PlayOption option,
        int cardId,
        CardInstance physicalCard)
    {
        if (string.IsNullOrEmpty(option.Variant))
        {
            return physicalCard.DefinitionId;
        }

        if (option.Variant.StartsWith("guhuo:", StringComparison.Ordinal))
        {
            return option.Variant["guhuo:".Length..];
        }

        if (FindViewAsSkillByVariant(user, option.Variant) is { } viewAs &&
            CardCatalog.TryGet(physicalCard.DefinitionId, out var originalDefinition) &&
            originalDefinition is not null &&
            viewAs.ResolvePlayPhaseConversion(this, user, cardId, physicalCard, originalDefinition) is { } converted)
        {
            return converted.Id;
        }

        return option.Variant switch
        {
            "zhangba" => "sha",
            "fire" => "huosha",
            _ => physicalCard.DefinitionId,
        };
    }

    private bool IsMuwuForbiddenOption(PlayOption option)
    {
        if (option.CardId is not { } cardId)
        {
            return false;
        }

        var physicalCard = State.Card(cardId);
        if (physicalCard.Color != CardColor.Black)
        {
            return false;
        }

        var user = State.Player(State.CurrentPlayerId);
        var definitionId = ResolvePlayOptionDefinitionId(user, option, cardId, physicalCard);
        if (!CardCatalog.TryGet(definitionId, out var definition) || definition is null ||
            definition.Category is not (CardCategory.Trick or CardCategory.DelayedTrick))
        {
            return false;
        }

        return option.TargetIds.Any(targetId =>
            IsTargetProhibited(State.Player(targetId), user, definition, physicalCard.Suit));
    }

    internal void AddConvertedSlashOptions(
        List<PlayOption> options,
        PlayerState player,
        int cardId,
        string variant,
        string skillName,
        bool ignoreDistance = false,
        string slashDefinitionId = "sha")
    {
        if (!CanUseSlashInPlayPhase(player))
        {
            return;
        }

        var slashDefinition = CardCatalog.Get(slashDefinitionId);
        var attackRange = ignoreDistance ? int.MaxValue : DistanceCalculator.AttackRange(State, player.Id);
        foreach (var target in State.AlivePlayers
                     .Where(target => target.Id != player.Id &&
                                      !IsKongchengProtected(target) &&
                                      DistanceCalculator.Distance(State, player.Id, target.Id) <= attackRange)
                     .OrderBy(target => target.Seat))
        {
            options.Add(CreateCardOption(
                cardId,
                slashDefinition,
                [target.Id],
                $"{skillName}：将一张牌当【{slashDefinition.Name}】对 {target.Name} 使用",
                variant: variant));
        }
    }

    internal void AddQixiOptions(List<PlayOption> options, PlayerState player, int cardId)
    {
        var guoheDefinition = CardCatalog.Get("guohe");
        foreach (var target in State.AlivePlayers
                     .Where(target => target.Id != player.Id && HasAnyZoneCards(target))
                     .OrderBy(target => target.Seat))
        {
            options.Add(CreateCardOption(
                cardId,
                guoheDefinition,
                [target.Id],
                $"奇袭：将黑色牌当【过河拆桥】对 {target.Name} 使用",
                variant: "qixi"));
        }
    }

    internal void AddGuoseOptions(List<PlayOption> options, PlayerState player, int cardId)
    {
        var lebuDefinition = CardCatalog.Get("lebu");
        foreach (var target in State.AlivePlayers
                     .Where(target => target.Id != player.Id &&
                                      !IsTargetProhibited(target, player, lebuDefinition, State.Card(cardId).Suit) &&
                                      !HasDelayedTrick(target, "lebu"))
                     .OrderBy(target => target.Seat))
        {
            options.Add(CreateCardOption(
                cardId,
                lebuDefinition,
                [target.Id],
                $"国色：将方块牌当【乐不思蜀】对 {target.Name} 使用",
                variant: "guose"));
        }
    }

    internal void AddLianhuanOptions(List<PlayOption> options, PlayerState player, int cardId)
    {
        var definition = CardCatalog.Get("tiesuo");
        options.Add(CreateCardOption(
            cardId, definition, [], "连环：将梅花牌当【铁索连环】重铸", variant: "lianhuan"));
        var candidates = State.AlivePlayers.OrderBy(candidate => candidate.Seat).ToArray();
        for (var i = 0; i < candidates.Length; i++)
        {
            options.Add(CreateCardOption(
                cardId,
                definition,
                [candidates[i].Id],
                $"连环：将梅花牌当【铁索连环】对 {candidates[i].Name} 使用",
                variant: "lianhuan"));
            for (var j = i + 1; j < candidates.Length; j++)
            {
                options.Add(CreateCardOption(
                    cardId,
                    definition,
                    [candidates[i].Id, candidates[j].Id],
                    $"连环：将梅花牌当【铁索连环】对 {candidates[i].Name}、{candidates[j].Name} 使用",
                    variant: "lianhuan"));
            }
        }
    }

    internal void AddHuogongOptions(List<PlayOption> options, PlayerState player, int cardId)
    {
        var definition = CardCatalog.Get("huogong");
        foreach (var target in State.AlivePlayers
                     .Where(candidate => candidate.Hand.Count > 0)
                     .OrderBy(candidate => candidate.Seat))
        {
            options.Add(CreateCardOption(
                cardId,
                definition,
                [target.Id],
                $"火计：将红色牌当【火攻】对 {target.Name} 使用",
                variant: "huoji"));
        }
    }

    internal void AddShuangxiongOptions(List<PlayOption> options, PlayerState player, int cardId)
    {
        var definition = CardCatalog.Get("juedou");
        foreach (var target in State.AlivePlayers
                     .Where(candidate => candidate.Id != player.Id && !IsKongchengProtected(candidate))
                     .OrderBy(candidate => candidate.Seat))
        {
            options.Add(CreateCardOption(
                cardId,
                definition,
                [target.Id],
                $"双雄：将此牌当【决斗】对 {target.Name} 使用",
                variant: "shuangxiong"));
        }
    }

    internal static void AddJiuchiOptions(List<PlayOption> options, int cardId)
    {
        options.Add(CreateCardOption(
            cardId,
            CardCatalog.Get("jiu"),
            [],
            "酒池：将黑桃牌当【酒】使用",
            variant: "jiuchi"));
    }

    internal void AddDuanliangOptions(List<PlayOption> options, PlayerState player, int cardId)
    {
        var definition = CardCatalog.Get("bingliang");
        foreach (var target in State.AlivePlayers
                     .Where(candidate =>
                         candidate.Id != player.Id &&
                         !HasDelayedTrick(candidate, "bingliang") &&
                         (IgnoresTrickDistance(player) ||
                          DistanceCalculator.Distance(State, player.Id, candidate.Id) <= 1))
                     .OrderBy(candidate => candidate.Seat))
        {
            options.Add(CreateCardOption(
                cardId,
                definition,
                [target.Id],
                $"断粮：将黑色牌当【兵粮寸断】对 {target.Name} 使用",
                variant: "duanliang"));
        }
    }

    internal static bool HasAnyZoneCards(PlayerState player) =>
        player.Hand.Count > 0 || player.Equipment.Count > 0 || player.JudgmentArea.Count > 0;

    private bool HasDelayedTrick(PlayerState player, string definitionId) =>
        player.JudgmentArea.Any(cardId => State.Card(cardId).DefinitionId == definitionId);

    internal static PlayOption CreateCardOption(
        int cardId,
        CardDefinition definition,
        IReadOnlyList<int> targetIds,
        string label,
        string? variant = null,
        IReadOnlyList<int>? extraCardIds = null)
    {
        var optionId = targetIds.Count == 0
            ? $"card:{cardId}"
            : $"card:{cardId}:targets:{string.Join(',', targetIds)}";
        if (extraCardIds is { Count: > 0 })
        {
            optionId += $":plus:{string.Join(',', extraCardIds)}";
        }

        if (!string.IsNullOrEmpty(variant))
        {
            optionId += $":{variant}";
        }

        return new PlayOption
        {
            Id = optionId,
            Kind = PlayOptionKind.UseCard,
            CardId = cardId,
            TargetIds = targetIds,
            ExtraCardIds = extraCardIds ?? Array.Empty<int>(),
            Variant = variant,
            CardName = definition.Name,
            Label = label,
        };
    }

    internal bool CanUseSlashInPlayPhase(PlayerState player)
    {
        if (player.Flags.Contains("天义败") || player.Flags.Contains("陷阵败"))
        {
            return false;
        }

        if (IgnoresSlashLimit(player))
        {
            return true;
        }

        if (player.Equipment.TryGetValue(EquipSlot.Weapon, out var weaponId) &&
            State.Card(weaponId).DefinitionId == "zhuge")
        {
            return true;
        }

        if (player.Flags.Contains("天义胜"))
        {
            return State.ShaUsesThisPlayPhase < 2;
        }

        return State.ShaUsesThisPlayPhase < 1;
    }

    private async Task ExecuteCardPlayAsync(PlayerState player, PlayOption option, CancellationToken cancellationToken)
    {
        if (option.CardId is not { } cardId)
        {
            throw new GameRuleException("A card-play option must identify a card.");
        }

        if (!player.Hand.Contains(cardId) && !player.MuniuCards.Contains(cardId))
        {
            throw new GameRuleException($"Card {cardId} is not in player {player.Id}'s hand or 木牛流马.");
        }

        var definition = option.Variant is null or "" or "fire"
            ? CardCatalog.Get(GetEffectiveCardDefinitionId(player, State.Card(cardId)))
            : CardCatalog.Get(State.Card(cardId).DefinitionId);

        if (option.Variant is not null &&
            option.Variant.StartsWith("guhuo:", StringComparison.Ordinal))
        {
            definition = CardCatalog.Get(option.Variant["guhuo:".Length..]);
        }

        if (!string.IsNullOrEmpty(option.Variant) &&
            option.Variant != "fire" &&
            option.Variant != "zhangba" &&
            !option.Variant.StartsWith("guhuo:", StringComparison.Ordinal) &&
            FindViewAsSkillByVariant(player, option.Variant) is { } multiViewAs &&
            await multiViewAs.TryExecuteMultiCardPlayAsync(this, player, option, cancellationToken))
        {
            return;
        }

        if (option.Variant == "zhangba")
        {
            await ExecuteZhangbaSlashAsync(player, option, cancellationToken);
            return;
        }

        if (option.Variant == "fire")
        {
            if (definition.Id != "sha" || !HasEquipment(player, EquipSlot.Weapon, "zhuque"))
            {
                throw new GameRuleException("Invalid 朱雀羽扇 fire-conversion option.");
            }

            definition = CardCatalog.Get("huosha");
        }

        if (!string.IsNullOrEmpty(option.Variant) &&
            option.Variant != "fire" &&
            !option.Variant.StartsWith("guhuo:", StringComparison.Ordinal))
        {
            var physicalCard = State.Card(cardId);
            var viewAs = FindViewAsSkillByVariant(player, option.Variant) ??
                throw new GameRuleException($"Invalid {option.Variant} conversion option.");
            definition = viewAs.ResolvePlayPhaseConversion(this, player, cardId, physicalCard, definition) ??
                throw new GameRuleException($"Invalid {viewAs.Name} conversion option.");
        }

        if (option.TargetIds.Any(targetId =>
                IsTargetProhibited(State.Player(targetId), player, definition, State.Card(cardId).Suit)))
        {
            throw new GameRuleException("Target is prohibited by a target-prohibition skill.");
        }

        if (definition.Category == CardCategory.Trick)
        {
            var trickEvent = new GameEvent
            {
                Type = GameEventType.TrickUsed,
                Source = player,
                CardId = cardId,
                CardDefinition = definition,
            };
            await TriggerAsync(trickEvent, cancellationToken);
            if (trickEvent.Cancel || !player.Alive || State.Winner != GameWinner.None)
            {
                return;
            }
        }

        if (IsSlashDefinition(definition.Id))
        {
            var targets = option.TargetIds.Select(id => State.Player(id)).ToArray();
            if (targets.Length is < 1 or > 3)
            {
                throw new GameRuleException("A 杀 play must have one to three targets.");
            }

            var maxSlashTargets = 1;
            if (HasEquipment(player, EquipSlot.Weapon, "fangtian") && player.Hand.Count == 1)
            {
                maxSlashTargets += 2;
            }

            if (player.Flags.Contains("天义胜"))
            {
                maxSlashTargets += 1;
            }

            if (targets.Length > maxSlashTargets)
            {
                throw new GameRuleException("Too many 杀 targets for current weapons and skills.");
            }

            if (targets.Select(target => target.Id).Distinct().Count() != targets.Length ||
                targets.Any(target => !target.Alive || target.Id == player.Id || IsKongchengProtected(target)))
            {
                throw new GameRuleException("Every 杀 target must be a different living other player.");
            }

            var allXianzhen = player.XianzhenTargetId is { } xzId &&
                              targets.All(target => target.Id == xzId);
            if (!allXianzhen && !CanUseSlashInPlayPhase(player))
            {
                throw new GameRuleException("This player has already used 杀 this play phase.");
            }

            var attackRange = DistanceCalculator.AttackRange(State, player.Id);
            var ignoreSlashDistance = allXianzhen ||
                                      player.Flags.Contains("天义胜") ||
                                      IgnoresSlashDistance(player, State.Card(cardId));
            if (!ignoreSlashDistance &&
                targets.Any(target =>
                    target.Id != player.XianzhenTargetId &&
                    DistanceCalculator.Distance(State, player.Id, target.Id) > attackRange))
            {
                throw new GameRuleException("The 杀 target is out of attack range.");
            }

            RemoveHandCard(player, cardId);
            State.ProcessingArea.Add(cardId);
            if (!allXianzhen)
            {
                State.ShaUsesThisPlayPhase++;
            }
            State.Log.Add(
                $"Player {player.Id} uses [{definition.Name}] on {string.Join(", ", targets.Select(target => target.Id))}.");

            var damageAmount = 1 + player.SlashDamageBonus + (player.Flags.Contains("裸衣") ? 1 : 0);
            player.SlashDamageBonus = 0;
            var orderedTargets = AlivePlayersInActionOrderStartingFrom(player.Id)
                .Where(candidate => targets.Any(target => target.Id == candidate.Id))
                .ToArray();
            foreach (var target in orderedTargets)
            {
                if (!target.Alive || !player.Alive)
                {
                    continue;
                }

                await ResolveSlashAsync(player, target, definition, cardId, damageAmount, cancellationToken);
                if (State.Winner != GameWinner.None)
                {
                    break;
                }
            }

            DiscardProcessingArea();
            return;
        }

        switch (definition.Id)
        {
            case "tao":
                RemoveHandCard(player, cardId);
                State.ProcessingArea.Add(cardId);
                if (player.Hp < player.MaxHp || player.BuquCards.Count > 0)
                {
                    HealPlayer(player, 1);
                }

                DiscardProcessingArea();
                return;

            case "wuzhong":
                RemoveHandCard(player, cardId);
                State.ProcessingArea.Add(cardId);
                State.Log.Add($"Player {player.Id} uses [无中生有].");
                if (!await AskNullificationAsync(definition.Name, player, cancellationToken))
                {
                    await DrawCardsAsync(player.Id, 2, cancellationToken);
                }

                DiscardProcessingArea();
                return;

            case "wanjian":
            case "nanman":
            {
                RemoveHandCard(player, cardId);
                State.ProcessingArea.Add(cardId);
                State.Log.Add($"Player {player.Id} uses [{definition.Name}].");
                var targets = AlivePlayersInActionOrderStartingFrom(player.Id)
                    .Where(target =>
                        target.Id != player.Id &&
                        !IsTargetProhibited(target, player, definition, State.Card(cardId).Suit))
                    .ToArray();
                foreach (var target in targets)
                {
                    if (!target.Alive)
                    {
                        continue;
                    }

                    if (await AskNullificationAsync(definition.Name, target, cancellationToken))
                    {
                        continue;
                    }

                    await ResolveAoeTargetAsync(player, target, definition.Id, cardId, cancellationToken);
                    if (State.Winner != GameWinner.None)
                    {
                        break;
                    }
                }

                if (definition.Id == "nanman")
                {
                    await TriggerAsync(
                        new GameEvent
                        {
                            Type = GameEventType.NanmanResolved,
                            Source = player,
                            CardId = cardId,
                            CardDefinition = definition,
                        },
                        cancellationToken);
                }

                DiscardProcessingArea();
                return;
            }

            case "taoyuan":
            {
                RemoveHandCard(player, cardId);
                State.ProcessingArea.Add(cardId);
                State.Log.Add($"Player {player.Id} uses [桃园结义].");
                foreach (var target in AlivePlayersInActionOrderStartingFrom(player.Id).ToArray())
                {
                    if (await AskNullificationAsync(definition.Name, target, cancellationToken))
                    {
                        continue;
                    }

                    if (target.Hp < target.MaxHp || target.BuquCards.Count > 0)
                    {
                        HealPlayer(target, 1);
                    }
                }

                DiscardProcessingArea();
                return;
            }

            case "jiu":
            {
                if (player.UsedJiuThisTurn)
                {
                    throw new GameRuleException("【酒】每回合限使用一次。");
                }

                RemoveHandCard(player, cardId);
                State.ProcessingArea.Add(cardId);
                player.UsedJiuThisTurn = true;
                player.SlashDamageBonus += 1;
                State.Log.Add($"Player {player.Id} uses [酒]; next 杀 this turn deals +1 damage.");
                DiscardProcessingArea();
                return;
            }

            case "juedou":
            {
                if (option.TargetIds.Count != 1)
                {
                    throw new GameRuleException("A 决斗 play must have exactly one target.");
                }

                var target = State.Player(option.TargetIds[0]);
                if (!target.Alive || target.Id == player.Id || IsKongchengProtected(target))
                {
                    throw new GameRuleException("A 决斗 target must be another living player.");
                }

                RemoveHandCard(player, cardId);
                State.ProcessingArea.Add(cardId);
                State.Log.Add($"Player {player.Id} uses [决斗] on player {target.Id}.");
                if (await AskNullificationAsync(definition.Name, target, cancellationToken))
                {
                    DiscardProcessingArea();
                    return;
                }

                await ResolveDuelAsync(player, target, cardId, cancellationToken);
                DiscardProcessingArea();
                return;
            }

            case "guohe":
            case "shunshou":
            {
                if (option.TargetIds.Count != 1)
                {
                    throw new GameRuleException($"A {definition.Name} play must have exactly one target.");
                }

                var target = State.Player(option.TargetIds[0]);
                if (!target.Alive || target.Id == player.Id ||
                    IsTargetProhibited(target, player, definition, State.Card(cardId).Suit))
                {
                    throw new GameRuleException($"Invalid target for {definition.Name}.");
                }

                if (!HasAnyZoneCards(target))
                {
                    // Target may have spent their last card during 无谋 dying resolution before this trick resolves.
                    RemoveHandCard(player, cardId);
                    State.DiscardPile.Add(cardId);
                    State.Log.Add($"Player {target.Id} has no cards left; [{definition.Name}] has no effect.");
                    return;
                }

                if (definition.Id == "shunshou" &&
                    !IgnoresTrickDistance(player) &&
                    DistanceCalculator.Distance(State, player.Id, target.Id) > 1)
                {
                    throw new GameRuleException("The 顺手牵羊 target is out of distance.");
                }

                RemoveHandCard(player, cardId);
                State.ProcessingArea.Add(cardId);
                State.Log.Add($"Player {player.Id} uses [{definition.Name}] on player {target.Id}.");
                if (await AskNullificationAsync(definition.Name, target, cancellationToken))
                {
                    DiscardProcessingArea();
                    return;
                }

                if (!HasAnyZoneCards(target))
                {
                    // The target may have used their last card as 无懈可击; then there is nothing to take.
                    State.Log.Add($"Player {target.Id} has no cards left after nullification; [{definition.Name}] has no effect.");
                    DiscardProcessingArea();
                    return;
                }

                var targetCardOption = await AskTargetCardAsync(player, target, cancellationToken);
                var takenCardId = TakeTargetCard(target, targetCardOption);
                if (definition.Id == "guohe")
                {
                    State.DiscardPile.Add(takenCardId);
                }
                else
                {
                    player.Hand.Add(takenCardId);
                }

                DiscardProcessingArea();
                return;
            }

            case "wugu":
            {
                RemoveHandCard(player, cardId);
                State.ProcessingArea.Add(cardId);
                State.Log.Add($"Player {player.Id} uses [五谷丰登].");

                var revealCount = State.AlivePlayers.Count();
                var revealed = (await ExecuteAsync(
                    TakeFromDrawPileAction.ToProcessingArea(
                        revealCount,
                        sourceId: player.Id,
                        reason: CardMoveReason.Reveal,
                        throwIfExhausted: true),
                    cancellationToken)).ToList();

                foreach (var chooser in AlivePlayersInActionOrderStartingFrom(player.Id).ToArray())
                {
                    if (revealed.Count == 0)
                    {
                        break;
                    }

                    if (await AskNullificationAsync(definition.Name, chooser, cancellationToken))
                    {
                        continue;
                    }

                    var request = new ChooseCardsRequest
                    {
                        PlayerId = chooser.Id,
                        Prompt = "五谷丰登：请选择一张亮出的牌",
                        CandidateCardIds = revealed.ToArray(),
                        MinCount = 1,
                        MaxCount = 1,
                        AllowCancel = false,
                    };
                    var selected = await AskChooseCardsAsync(request, cancellationToken);
                    var pickedCardId = selected[0];
                    revealed.Remove(pickedCardId);
                    if (!State.ProcessingArea.Remove(pickedCardId))
                    {
                        throw new GameRuleException($"Revealed card {pickedCardId} is missing from the processing area.");
                    }

                    chooser.Hand.Add(pickedCardId);
                }

                DiscardProcessingArea();
                return;
            }

            case "tiesuo":
            {
                if (option.TargetIds.Count == 0)
                {
                    RemoveHandCard(player, cardId);
                    State.DiscardPile.Add(cardId);
                    State.Log.Add($"Player {player.Id} recasts [铁索连环] and draws 1.");
                    await DrawCardsAsync(player.Id, 1, cancellationToken);
                    return;
                }

                if (option.TargetIds.Count > 2)
                {
                    throw new GameRuleException("铁索连环 can target at most two players.");
                }

                var targets = option.TargetIds.Select(id => State.Player(id)).ToArray();
                if (targets.Any(target => !target.Alive) ||
                    targets.Select(target => target.Id).Distinct().Count() != targets.Length)
                {
                    throw new GameRuleException("Invalid target list for 铁索连环.");
                }

                RemoveHandCard(player, cardId);
                State.ProcessingArea.Add(cardId);
                State.Log.Add(
                    $"Player {player.Id} uses [铁索连环] on {string.Join(", ", targets.Select(target => target.Id))}.");
                foreach (var target in targets)
                {
                    if (await AskNullificationAsync(definition.Name, target, cancellationToken))
                    {
                        continue;
                    }

                    target.IsChained = !target.IsChained;
                }

                DiscardProcessingArea();
                return;
            }

            case "huogong":
            {
                if (option.TargetIds.Count != 1)
                {
                    throw new GameRuleException("A 火攻 play must have exactly one target.");
                }

                var target = State.Player(option.TargetIds[0]);
                if (!target.Alive)
                {
                    throw new GameRuleException("A 火攻 target must be a living player.");
                }

                if (target.Hand.Count == 0)
                {
                    // Target may have spent their last card during 无谋 dying resolution before this trick resolves.
                    RemoveHandCard(player, cardId);
                    State.DiscardPile.Add(cardId);
                    State.Log.Add($"Player {target.Id} has no hand card to reveal; [火攻] has no effect.");
                    return;
                }

                RemoveHandCard(player, cardId);
                State.ProcessingArea.Add(cardId);
                State.Log.Add($"Player {player.Id} uses [火攻] on player {target.Id}.");
                if (await AskNullificationAsync(definition.Name, target, cancellationToken))
                {
                    DiscardProcessingArea();
                    return;
                }

                if (target.Hand.Count == 0)
                {
                    // 火攻 can legally target yourself; using your last hand card as 火攻 leaves
                    // the target with no hand card to reveal, so the effect fizzles.
                    State.Log.Add($"Player {target.Id} has no hand card to reveal; [火攻] has no effect.");
                    DiscardProcessingArea();
                    return;
                }

                var revealRequest = new ChooseCardsRequest
                {
                    PlayerId = target.Id,
                    Prompt = "火攻：请展示一张手牌",
                    CandidateCardIds = target.Hand.ToArray(),
                    MinCount = 1,
                    MaxCount = 1,
                    AllowCancel = false,
                };
                var revealed = await AskChooseCardsAsync(revealRequest, cancellationToken);
                var revealedCard = State.Card(revealed[0]);
                State.Log.Add($"Player {target.Id} reveals card {revealed[0]} ({revealedCard.Suit}).");

                var matching = player.Hand
                    .Where(heldId => State.Card(heldId).Suit == revealedCard.Suit)
                    .ToArray();
                if (matching.Length > 0)
                {
                    var discardRequest = new ChooseCardsRequest
                    {
                        PlayerId = player.Id,
                        Prompt = $"火攻：是否弃置一张与展示牌同花色（{revealedCard.Suit}）的手牌？",
                        CandidateCardIds = matching,
                        MinCount = 1,
                        MaxCount = 1,
                        AllowCancel = true,
                    };
                    var discarded = await AskChooseCardsAsync(discardRequest, cancellationToken);
                    if (discarded.Count == 1)
                    {
                        RemoveHandCard(player, discarded[0]);
                        State.ProcessingArea.Add(discarded[0]);
                        await DealDamageAsync(
                            player.Id,
                            target.Id,
                            1,
                            DamageNature.Fire,
                            cancellationToken,
                            causingCardId: cardId);
                    }
                }

                DiscardProcessingArea();
                return;
            }

            case "jiedao":
            {
                if (option.TargetIds.Count != 2)
                {
                    throw new GameRuleException("A 借刀杀人 play must identify the weapon holder and a 杀 target.");
                }

                var holder = State.Player(option.TargetIds[0]);
                var target = State.Player(option.TargetIds[1]);
                if (!holder.Alive || !target.Alive || IsKongchengProtected(target) ||
                    holder.Id == player.Id || holder.Id == target.Id)
                {
                    throw new GameRuleException("Invalid player in 借刀杀人 option.");
                }

                if (!holder.Equipment.ContainsKey(EquipSlot.Weapon))
                {
                    throw new GameRuleException("The 借刀杀人 holder has no weapon.");
                }

                if (DistanceCalculator.Distance(State, holder.Id, target.Id) >
                    DistanceCalculator.AttackRange(State, holder.Id))
                {
                    throw new GameRuleException("The 借刀杀人 target is out of the holder's attack range.");
                }

                RemoveHandCard(player, cardId);
                State.ProcessingArea.Add(cardId);
                State.Log.Add(
                    $"Player {player.Id} uses [借刀杀人] on player {holder.Id}, directing a 杀 at player {target.Id}.");
                if (await AskNullificationAsync(definition.Name, holder, cancellationToken))
                {
                    DiscardProcessingArea();
                    return;
                }

                var slashCandidates = GetSlashResponseCandidates(holder);
                var usedSlash = false;
                var jiedaoSlashRequest = new GameEvent
                {
                    Type = GameEventType.SlashRequested,
                    Source = player,
                    Target = holder,
                    Amount = 1,
                };
                await TriggerAsync(jiedaoSlashRequest, cancellationToken);
                if (jiedaoSlashRequest.Cancel && jiedaoSlashRequest.CardId is { } helpedCardId)
                {
                    usedSlash = true;
                    State.Log.Add(
                        $"Player {holder.Id} uses [激将] (card {helpedCardId}) as a 杀 on player {target.Id} due to 借刀杀人.");
                    await ResolveSlashAsync(
                        holder,
                        target,
                        CardCatalog.Get("sha"),
                        helpedCardId,
                        1,
                        cancellationToken);
                }

                if (!usedSlash && slashCandidates.Length > 0)
                {
                    var request = new ChooseCardsRequest
                    {
                        PlayerId = holder.Id,
                        Prompt = $"借刀杀人：是否对 {target.Name} 使用一张【杀】？",
                        CandidateCardIds = slashCandidates,
                        MinCount = 1,
                        MaxCount = 1,
                        AllowCancel = true,
                    };
                    var selected = await AskChooseCardsAsync(request, cancellationToken);
                    if (selected.Count == 1)
                    {
                        usedSlash = true;
                        var slashCardId = selected[0];
                        RemoveHandCard(holder, slashCardId);
                        State.ProcessingArea.Add(slashCardId);
                        var slashDefinition = CardCatalog.Get(State.Card(slashCardId).DefinitionId);
                        State.Log.Add(
                            $"Player {holder.Id} uses [{slashDefinition.Name}] on player {target.Id} due to 借刀杀人.");
                        await ResolveSlashAsync(
                            holder,
                            target,
                            slashDefinition,
                            slashCardId,
                            1,
                            cancellationToken);
                    }
                }

                if (!usedSlash &&
                    await TryZhangbaResponseSlashAsync(holder, $"借刀杀人（对 {target.Name}）", cancellationToken) is { } zhangbaCardId)
                {
                    usedSlash = true;
                    State.Log.Add(
                        $"Player {holder.Id} uses 丈八蛇矛 as a 杀 on player {target.Id} due to 借刀杀人.");
                    await ResolveSlashAsync(
                        holder,
                        target,
                        CardCatalog.Get("sha"),
                        zhangbaCardId,
                        1,
                        cancellationToken);
                }

                if (!usedSlash && holder.Equipment.Remove(EquipSlot.Weapon, out var weaponCardId))
                {
                    player.Hand.Add(weaponCardId);
                    State.Log.Add(
                        $"Player {player.Id} obtains player {holder.Id}'s weapon due to 借刀杀人.");
                }

                DiscardProcessingArea();
                return;
            }

            case "lebu":
            case "bingliang":
            case "shandian":
            {
                PlayerState target;
                if (definition.Id == "shandian")
                {
                    target = player;
                }
                else
                {
                    if (option.TargetIds.Count != 1)
                    {
                        throw new GameRuleException($"A {definition.Name} play must have exactly one target.");
                    }

                    target = State.Player(option.TargetIds[0]);
                    if (!target.Alive || target.Id == player.Id ||
                        IsTargetProhibited(target, player, definition, State.Card(cardId).Suit))
                    {
                        throw new GameRuleException($"A {definition.Name} target must be another living player.");
                    }

                    if (definition.Id == "bingliang" &&
                        !IgnoresTrickDistance(player) &&
                        DistanceCalculator.Distance(State, player.Id, target.Id) > 1)
                    {
                        throw new GameRuleException("The 兵粮寸断 target is out of distance.");
                    }
                }

                if (HasDelayedTrick(target, definition.Id))
                {
                    throw new GameRuleException($"Player {target.Id} already has 【{definition.Name}】 in the judgment area.");
                }

                RemoveHandCard(player, cardId);
                target.JudgmentArea.Add(cardId);
                State.Log.Add($"Player {player.Id} places [{definition.Name}] in player {target.Id}'s judgment area.");
                return;
            }
        }

        if (definition.Category == CardCategory.Equipment)
        {
            if (definition.EquipSlot is not { } slot)
            {
                throw new GameRuleException($"Equipment card {definition.Id} has no slot.");
            }

            RemoveHandCard(player, cardId);
            if (player.Equipment.TryGetValue(slot, out var oldCardId))
            {
                State.DiscardPile.Add(oldCardId);
                OnEquipmentLost(player, oldCardId);
                player.Equipment.Remove(slot);
            }

            player.Equipment[slot] = cardId;
            State.Log.Add($"Player {player.Id} equips [{definition.Name}] in {slot}.");
            return;
        }

        throw new GameRuleException($"Card [{definition.Name}] is not implemented as a playable card yet.");
    }

    internal bool IsKongchengProtected(PlayerState target) =>
        IsTargetProhibited(target, target, CardCatalog.Get("sha"));

    internal int[] GetJinkCandidates(PlayerState player)
    {
        return GetUsableHandAndMuniuCards(player).Where(cardId =>
        {
            var card = State.Card(cardId);
            return card.DefinitionId == "shan" || CanConvertCardForResponse(player, card, "shan");
        }).ToArray();
    }

    internal int[] GetSlashResponseCandidates(PlayerState player)
    {
        return GetUsableHandAndMuniuCards(player).Where(cardId =>
        {
            var card = State.Card(cardId);
            var effectiveId = GetEffectiveCardDefinitionId(player, card);
            return IsSlashDefinition(effectiveId) ||
                   CanConvertCardForResponse(player, card, "sha");
        }).ToArray();
    }

    /// <summary>丈八蛇矛：在需要打出或使用【杀】的响应时机，可将两张手牌（或木牛牌）当【杀】打出。</summary>
    internal async Task<int?> TryZhangbaResponseSlashAsync(
        PlayerState responder,
        string promptPrefix,
        CancellationToken cancellationToken)
    {
        if (!HasEquipment(responder, EquipSlot.Weapon, "zhangba"))
        {
            return null;
        }

        var pool = GetUsableHandAndMuniuCards(responder).ToArray();
        if (pool.Length < 2)
        {
            return null;
        }

        var selected = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = responder.Id,
                Prompt = $"{promptPrefix}：是否发动【丈八蛇矛】，将两张牌当【杀】打出？",
                CandidateCardIds = pool,
                MinCount = 2,
                MaxCount = 2,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count != 2 || selected[0] == selected[1])
        {
            return null;
        }

        RemoveHandCard(responder, selected[0]);
        RemoveHandCard(responder, selected[1]);
        State.ProcessingArea.Add(selected[0]);
        State.ProcessingArea.Add(selected[1]);
        State.Log.Add(
            $"Player {responder.Id} uses 丈八蛇矛 in response (cards {selected[0]}, {selected[1]} as 杀).");
        return selected[0];
    }

    private int[] GetDyingSaveCandidates(PlayerState dying, PlayerState rescuer)
    {
        return GetUsableHandAndMuniuCards(rescuer).Where(cardId =>
        {
            var card = State.Card(cardId);
            var effectiveId = GetEffectiveCardDefinitionId(rescuer, card);
            if (effectiveId == "tao")
            {
                return true;
            }

            if (rescuer.Id == dying.Id && effectiveId == "jiu")
            {
                return true;
            }

            return CanConvertCardForResponse(rescuer, card, "tao");
        }).ToArray();
    }

    private async Task ExecuteZhangbaSlashAsync(
        PlayerState player,
        PlayOption option,
        CancellationToken cancellationToken)
    {
        if (option.CardId is not { } firstCardId || option.ExtraCardIds.Count != 1)
        {
            throw new GameRuleException("A 丈八蛇矛 option must contain exactly two source cards.");
        }

        var secondCardId = option.ExtraCardIds[0];
        if (firstCardId == secondCardId ||
            !player.Hand.Contains(firstCardId) ||
            !player.Hand.Contains(secondCardId))
        {
            throw new GameRuleException("Both 丈八蛇矛 source cards must be in the player's hand.");
        }

        if (!HasEquipment(player, EquipSlot.Weapon, "zhangba"))
        {
            throw new GameRuleException("丈八蛇矛 is not equipped.");
        }

        if (option.TargetIds.Count != 1)
        {
            throw new GameRuleException("A 丈八蛇矛 杀 must have exactly one target.");
        }

        var target = State.Player(option.TargetIds[0]);
        if (!target.Alive || target.Id == player.Id)
        {
            throw new GameRuleException("A 杀 target must be another living player.");
        }

        if (!CanUseSlashInPlayPhase(player))
        {
            throw new GameRuleException("This player has already used 杀 this play phase.");
        }

        var attackRange = DistanceCalculator.AttackRange(State, player.Id);
        if (DistanceCalculator.Distance(State, player.Id, target.Id) > attackRange)
        {
            throw new GameRuleException("The 杀 target is out of attack range.");
        }

        RemoveHandCard(player, firstCardId);
        RemoveHandCard(player, secondCardId);
        State.ProcessingArea.Add(firstCardId);
        State.ProcessingArea.Add(secondCardId);
        State.ShaUsesThisPlayPhase++;
        State.Log.Add(
            $"Player {player.Id} uses 丈八蛇矛: cards {firstCardId},{secondCardId} count as [杀] on player {target.Id}.");

        var damageAmount = 1 + player.SlashDamageBonus + (player.Flags.Contains("裸衣") ? 1 : 0);
        player.SlashDamageBonus = 0;
        await ResolveSlashAsync(
            player,
            target,
            CardCatalog.Get("sha"),
            firstCardId,
            damageAmount,
            cancellationToken);
        DiscardProcessingArea();
    }

    internal async Task ResolveSlashAsync(
        PlayerState source,
        PlayerState target,
        CardDefinition definition,
        int causingCardId,
        int damageAmount,
        CancellationToken cancellationToken)
    {
        if (!target.Alive)
        {
            return;
        }

        if (target.Flags.Contains("智迟"))
        {
            State.Log.Add($"Player {target.Id}'s [智迟] invalidates player {source.Id}'s [{definition.Name}].");
            return;
        }

        var hasPhysicalSlashCard = State.Cards.TryGetValue(causingCardId, out var slashCard);
        var confirmEvent = new GameEvent
        {
            Type = GameEventType.SlashTargetConfirmed,
            Source = source,
            Target = target,
            CardId = hasPhysicalSlashCard ? causingCardId : null,
            CardDefinition = definition,
            Amount = damageAmount,
        };
        await TriggerAsync(confirmEvent, cancellationToken);
        if (confirmEvent.Cancel || !target.Alive || !source.Alive || State.Winner != GameWinner.None)
        {
            return;
        }

        var ignoreArmor = source.Equipment.TryGetValue(EquipSlot.Weapon, out var sourceWeaponId) &&
                          State.Card(sourceWeaponId).DefinitionId == "qinggang";
        if ((source.Flags.Contains("无前") && source.WuqianTargetId == target.Id) ||
            source.XianzhenTargetId == target.Id)
        {
            ignoreArmor = true;
        }

        var armorId = ignoreArmor ? null : GetArmorDefinitionId(target);
        if (armorId is not null)
        {
            if (armorId == "renwang" && hasPhysicalSlashCard && slashCard!.Color == CardColor.Black)
            {
                State.Log.Add($"Player {target.Id}'s 仁王盾 prevents the black [{definition.Name}].");
                return;
            }

            if (armorId == "tengjia" && definition.Id == "sha")
            {
                State.Log.Add($"Player {target.Id}'s 藤甲 prevents the normal [{definition.Name}].");
                return;
            }
        }

        var specifiedEvent = new GameEvent
        {
            Type = GameEventType.SlashSpecified,
            Source = source,
            Target = target,
            CardId = hasPhysicalSlashCard ? causingCardId : null,
            CardDefinition = definition,
            Amount = damageAmount,
        };
        await TriggerAsync(specifiedEvent, cancellationToken);
        if (specifiedEvent.Cancel || !target.Alive || !source.Alive || State.Winner != GameWinner.None)
        {
            return;
        }

        var jinkProhibited = specifiedEvent.JinkProhibited;

        await TryCixiongSwordAsync(source, target, cancellationToken);

        var jinksNeeded = GetRequiredJinksForSlash(source, target);
        if (!jinkProhibited)
        {
            var jinkRequest = new GameEvent
            {
                Type = GameEventType.JinkRequested,
                Source = source,
                Target = target,
                Amount = jinksNeeded,
            };
            await TriggerAsync(jinkRequest, cancellationToken);
            if (jinkRequest.Cancel)
            {
                jinksNeeded -= 1;
                if (jinksNeeded <= 0)
                {
                    await HandleDodgedSlashAsync(source, target, definition, causingCardId, damageAmount, cancellationToken);
                    return;
                }
            }
        }

        if (!jinkProhibited &&
            jinksNeeded > 0 &&
            !ignoreArmor &&
            await TryActivateBaguaAsync(target, cancellationToken))
        {
            await TriggerAsync(
                new GameEvent
                {
                    Type = GameEventType.JinkUsed,
                    Source = target,
                },
                cancellationToken);
            jinksNeeded -= 1;
            if (jinksNeeded <= 0)
            {
                await HandleDodgedSlashAsync(source, target, definition, causingCardId, damageAmount, cancellationToken);
                return;
            }

            State.Log.Add(
                $"Player {target.Id}'s 八卦阵 supplies one 闪; {jinksNeeded} more needed against 无双.");
        }

        var jinkCandidates = jinkProhibited ? Array.Empty<int>() : GetJinkCandidates(target);
        if (jinksNeeded > 0 && jinkCandidates.Length >= jinksNeeded)
        {
            var request = new ChooseCardsRequest
            {
                PlayerId = target.Id,
                Prompt = jinksNeeded == 1
                    ? $"{source.Name} 对你使用了【{definition.Name}】，请打出一张【闪】"
                    : $"{source.Name} 对你使用了【{definition.Name}】（无双），请打出 {jinksNeeded} 张【闪】",
                CandidateCardIds = jinkCandidates,
                MinCount = jinksNeeded,
                MaxCount = jinksNeeded,
                AllowCancel = true,
            };
            var selected = await AskChooseCardsAsync(request, cancellationToken);
            if (selected.Count == jinksNeeded)
            {
                foreach (var jinkId in selected)
                {
                    RemoveHandCard(target, jinkId);
                    State.ProcessingArea.Add(jinkId);
                }

                State.Log.Add(
                    $"Player {target.Id} responds with [闪] x{selected.Count} to player {source.Id}'s [{definition.Name}].");
                foreach (var jinkId in selected)
                {
                    if (!target.Alive || State.Winner != GameWinner.None)
                    {
                        break;
                    }

                    await TriggerAsync(
                        new GameEvent
                        {
                            Type = GameEventType.JinkUsed,
                            Source = target,
                            CardId = jinkId,
                            CardIds = [jinkId],
                        },
                        cancellationToken);
                }

                await HandleDodgedSlashAsync(source, target, definition, causingCardId, damageAmount, cancellationToken);
                return;
            }
        }

        if (await TryHanbingAsync(source, target, cancellationToken))
        {
            return;
        }

        if (source.Equipment.TryGetValue(EquipSlot.Weapon, out var weaponCardId) &&
            State.Card(weaponCardId).DefinitionId == "guding" &&
            target.Hand.Count == 0)
        {
            damageAmount += 1;
            State.Log.Add($"Player {source.Id}'s 古锭刀 increases damage (target has no hand cards).");
        }

        await DealDamageAsync(
            source.Id,
            target.Id,
            damageAmount,
            SlashNature(definition.Id),
            cancellationToken,
            causingCardId: hasPhysicalSlashCard ? causingCardId : null,
            ignoreArmor: ignoreArmor);
        if (source.Alive && target.Alive)
        {
            await TriggerAsync(
                new GameEvent
                {
                    Type = GameEventType.SlashDamaged,
                    Source = source,
                    Target = target,
                    CardId = hasPhysicalSlashCard ? causingCardId : null,
                    CardDefinition = definition,
                    Amount = damageAmount,
                },
                cancellationToken);
            if (source.Alive && target.Alive && State.Winner == GameWinner.None)
            {
                await TryQilinBowAsync(source, target, cancellationToken);
            }
        }
    }

    internal async Task ResolveAoeTargetAsync(
        PlayerState source,
        PlayerState target,
        string aoeDefinitionId,
        int causingCardId,
        CancellationToken cancellationToken)
    {
        if (target.Flags.Contains("智迟"))
        {
            State.Log.Add($"Player {target.Id}'s [智迟] prevents [{aoeDefinitionId}].");
            return;
        }

        if (GetArmorDefinitionId(target) == "tengjia")
        {
            State.Log.Add($"Player {target.Id}'s 藤甲 prevents [{aoeDefinitionId}].");
            return;
        }

        var expectsSlash = aoeDefinitionId == "nanman";
        if (IsImmuneToAoe(target, aoeDefinitionId))
        {
            State.Log.Add($"Player {target.Id} is immune to [{aoeDefinitionId}] via AOE immunity skill.");
            return;
        }

        if (expectsSlash)
        {
            var slashRequest = new GameEvent
            {
                Type = GameEventType.SlashRequested,
                Source = source,
                Target = target,
                Amount = 1,
            };
            await TriggerAsync(slashRequest, cancellationToken);
            if (slashRequest.Cancel)
            {
                return;
            }
        }
        else
        {
            var jinkRequest = new GameEvent
            {
                Type = GameEventType.JinkRequested,
                Source = source,
                Target = target,
                Amount = 1,
            };
            await TriggerAsync(jinkRequest, cancellationToken);
            if (jinkRequest.Cancel)
            {
                return;
            }
        }

        if (!expectsSlash && await TryActivateBaguaAsync(target, cancellationToken))
        {
            await TriggerAsync(
                new GameEvent
                {
                    Type = GameEventType.JinkUsed,
                    Source = target,
                },
                cancellationToken);
            return;
        }

        var responseName = expectsSlash ? "杀" : "闪";
        var candidates = expectsSlash
            ? GetSlashResponseCandidates(target)
            : GetJinkCandidates(target);

        if (candidates.Length > 0)
        {
            var sourceCardName = expectsSlash ? "南蛮入侵" : "万箭齐发";
            var request = new ChooseCardsRequest
            {
                PlayerId = target.Id,
                Prompt = $"{source.Name} 使用了【{sourceCardName}】，请打出一张【{responseName}】",
                CandidateCardIds = candidates,
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            };
            var selected = await AskChooseCardsAsync(request, cancellationToken);
            if (selected.Count == 1)
            {
                var responseId = selected[0];
                RemoveHandCard(target, responseId);
                State.ProcessingArea.Add(responseId);
                State.Log.Add($"Player {target.Id} answers [{sourceCardName}] with [{responseName}].");
                if (!expectsSlash)
                {
                    await TriggerAsync(
                        new GameEvent
                        {
                            Type = GameEventType.JinkUsed,
                            Source = target,
                            CardId = responseId,
                        },
                        cancellationToken);
                }

                return;
            }
        }

        if (expectsSlash &&
            await TryZhangbaResponseSlashAsync(target, "南蛮入侵", cancellationToken) is not null)
        {
            State.Log.Add($"Player {target.Id} answers [南蛮入侵] with 丈八蛇矛.");
            return;
        }

        await DealDamageAsync(
            source.Id,
            target.Id,
            1,
            DamageNature.Normal,
            cancellationToken,
            causingCardId: causingCardId);
    }

    /// <summary>
    /// Asks every living player, in action order, for 【无懈可击】. Each played copy toggles whether the
    /// pending trick effect is nullified, and another copy may counter the previous one.
    /// Played copies stay in the processing area for the caller to discard.
    /// </summary>
    internal async Task<bool> AskNullificationAsync(
        string cardName,
        PlayerState? target,
        CancellationToken cancellationToken)
    {
        var nullified = false;

        while (true)
        {
            var someonePlayed = false;
            foreach (var responder in AlivePlayersInActionOrderStartingFrom(State.CurrentPlayerId).ToArray())
            {
                var wuxieCards = GetUsableHandAndMuniuCards(responder)
                    .Where(cardId =>
                    {
                        var card = State.Card(cardId);
                        return card.DefinitionId == "wuxie" ||
                               CanConvertCardForResponse(responder, card, "wuxie");
                    })
                    .ToArray();
                if (wuxieCards.Length == 0)
                {
                    continue;
                }

                var prompt = nullified
                    ? "是否使用【无懈可击】抵消上一张【无懈可击】？"
                    : target is null
                        ? $"是否使用【无懈可击】抵消【{cardName}】？"
                        : $"是否使用【无懈可击】抵消【{cardName}】对 {target.Name} 的效果？";
                var request = new ChooseCardsRequest
                {
                    PlayerId = responder.Id,
                    Prompt = prompt,
                    CandidateCardIds = wuxieCards,
                    MinCount = 1,
                    MaxCount = 1,
                    AllowCancel = true,
                };
                var selected = await AskChooseCardsAsync(request, cancellationToken);
                if (selected.Count == 0)
                {
                    continue;
                }

                var wuxieId = selected[0];
                RemoveHandCard(responder, wuxieId);
                State.ProcessingArea.Add(wuxieId);
                nullified = !nullified;
                someonePlayed = true;
                State.Log.Add(
                    $"Player {responder.Id} plays [无懈可击]; effect is {(nullified ? "nullified" : "restored")}.");
                await TriggerAsync(
                    new GameEvent
                    {
                        Type = GameEventType.TrickUsed,
                        Source = responder,
                        CardId = wuxieId,
                        CardDefinition = CardCatalog.Get("wuxie"),
                    },
                    cancellationToken);
                if (State.Winner != GameWinner.None)
                {
                    return nullified;
                }

                break;
            }

            if (!someonePlayed)
            {
                break;
            }
        }

        return nullified;
    }

    internal async Task ResolveDuelAsync(
        PlayerState user,
        PlayerState target,
        int duelCardId,
        CancellationToken cancellationToken)
    {
        await TriggerAsync(
            new GameEvent
            {
                Type = GameEventType.DuelTargetConfirmed,
                Source = user,
                Target = target,
                CardId = duelCardId,
                CardDefinition = CardCatalog.Get("juedou"),
            },
            cancellationToken);

        var responder = target;
        var opponent = user;

        while (State.Winner == GameWinner.None && user.Alive && target.Alive)
        {
            var required = GetRequiredSlashesForDuel(opponent, responder);
            var candidates = GetSlashResponseCandidates(responder);
            var played = false;
            var duelSlashRequest = new GameEvent
            {
                Type = GameEventType.SlashRequested,
                Source = opponent,
                Target = responder,
                Amount = required,
            };
            await TriggerAsync(duelSlashRequest, cancellationToken);
            if (duelSlashRequest.Cancel)
            {
                played = true;
                State.Log.Add($"Player {responder.Id} answers [决斗] with a 杀 through [激将].");
            }

            if (!played && candidates.Length >= required)
            {
                var request = new ChooseCardsRequest
                {
                    PlayerId = responder.Id,
                    Prompt = required == 1
                        ? $"{opponent.Name} 与你决斗：请打出一张【杀】，否则受到 1 点伤害"
                        : $"{opponent.Name} 与你决斗（无双）：请打出 {required} 张【杀】，否则受到 1 点伤害",
                    CandidateCardIds = candidates,
                    MinCount = required,
                    MaxCount = required,
                    AllowCancel = true,
                };
                var selected = await AskChooseCardsAsync(request, cancellationToken);
                if (selected.Count == required)
                {
                    foreach (var cardId in selected)
                    {
                        RemoveHandCard(responder, cardId);
                        State.ProcessingArea.Add(cardId);
                    }

                    played = true;
                    State.Log.Add($"Player {responder.Id} answers [决斗] with {required} 杀.");
                }
            }

            if (!played && HasEquipment(responder, EquipSlot.Weapon, "zhangba"))
            {
                var needed = required;
                var zhangbaPlayed = 0;
                while (zhangbaPlayed < needed &&
                       await TryZhangbaResponseSlashAsync(
                           responder,
                           $"{opponent.Name} 决斗（第 {zhangbaPlayed + 1}/{needed} 张杀）",
                           cancellationToken) is not null)
                {
                    zhangbaPlayed++;
                }

                if (zhangbaPlayed == needed)
                {
                    played = true;
                    State.Log.Add($"Player {responder.Id} answers [决斗] with {needed} 杀 via 丈八蛇矛.");
                }
            }

            if (!played)
            {
                var duelDamage = 1 + (opponent.Flags.Contains("裸衣") ? 1 : 0);
                await DealDamageAsync(
                    opponent.Id,
                    responder.Id,
                    duelDamage,
                    DamageNature.Normal,
                    cancellationToken,
                    causingCardId: duelCardId);
                break;
            }

            (responder, opponent) = (opponent, responder);
        }
    }

    internal async Task<TargetCardOption> AskTargetCardAsync(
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

        for (var i = 0; i < target.JudgmentArea.Count; i++)
        {
            var cardId = target.JudgmentArea[i];
            options.Add(new TargetCardOption
            {
                Id = $"judgment:{i}",
                Zone = TargetCardZone.Judgment,
                Index = i,
                CardId = cardId,
                Label = $"判定区【{CardCatalog.Get(State.Card(cardId).DefinitionId).Name}】",
            });
        }

        if (options.Count == 0)
        {
            throw new GameRuleException($"Player {target.Id} has no cards to choose.");
        }

        var request = new ChooseTargetCardRequest
        {
            PlayerId = chooser.Id,
            Prompt = $"请选择 {target.Name} 区域里的一张牌",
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

    internal int TakeTargetCard(PlayerState target, TargetCardOption option)
    {
        switch (option.Zone)
        {
            case TargetCardZone.Hand:
                if (option.Index < 0 || option.Index >= target.Hand.Count)
                {
                    throw new GameRuleException("Selected hand index is out of range.");
                }

                var handCardId = target.Hand[option.Index];
                RemoveHandCardAt(target, option.Index);
                return handCardId;

            case TargetCardZone.Equipment:
                if (option.EquipSlot is not { } slot ||
                    !target.Equipment.Remove(slot, out var equipmentCardId))
                {
                    throw new GameRuleException("Selected equipment slot is empty.");
                }

                OnEquipmentLost(target, equipmentCardId);
                return equipmentCardId;

            case TargetCardZone.Judgment:
                if (option.Index < 0 || option.Index >= target.JudgmentArea.Count)
                {
                    throw new GameRuleException("Selected judgment index is out of range.");
                }

                var judgmentCardId = target.JudgmentArea[option.Index];
                target.JudgmentArea.RemoveAt(option.Index);
                return judgmentCardId;

            default:
                throw new InvalidOperationException($"Unknown target card zone {option.Zone}.");
        }
    }

    internal void DiscardProcessingArea()
    {
        if (State.ProcessingArea.Count == 0)
        {
            return;
        }

        State.DiscardPile.AddRange(State.ProcessingArea);
        State.ProcessingArea.Clear();
    }

    internal IEnumerable<PlayerState> AlivePlayersInActionOrderStartingFrom(int playerId)
    {
        var startIndex = State.Players.FindIndex(player => player.Id == playerId);
        if (startIndex < 0)
        {
            startIndex = 0;
        }

        for (var offset = 0; offset < State.Players.Count; offset++)
        {
            var player = State.Players[(startIndex + offset) % State.Players.Count];
            if (player.Alive)
            {
                yield return player;
            }
        }
    }
}
