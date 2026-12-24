using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    /// <summary>
    /// 于吉·蛊惑（简化版）：每回合限一次，扣置一张手牌并声明一张基本牌或普通锦囊牌；
    /// 其他角色依次选择是否质疑。无人质疑则按声明牌结算；被质疑时亮出：
    /// 若为真，质疑者各失去 1 点体力且牌按声明结算；若为假，牌作废且质疑者各摸一张牌。
    /// </summary>
    internal async Task ExecuteGuhuoAsync(PlayerState player, CancellationToken cancellationToken)
    {
        if (player.UsedSkillsThisTurn.Contains("蛊惑"))
        {
            throw new GameRuleException("蛊惑 may only be used once per turn.");
        }

        if (player.Hand.Count == 0)
        {
            return;
        }

        var declarations = BuildGuhuoDeclarationOptions(player);
        if (declarations.Count == 0)
        {
            return;
        }

        var cardChoice = await AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = player.Id,
                Prompt = "蛊惑：请选择一张手牌扣置（声明前不展示）",
                CandidateCardIds = player.Hand.ToArray(),
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (cardChoice.Count != 1)
        {
            return;
        }

        var hiddenCardId = cardChoice[0];
        var declaredChoice = await AskChoiceAsync(
            player,
            "蛊惑：声明此牌为哪一张基本牌或普通锦囊牌？",
            declarations,
            cancellationToken);
        if (declaredChoice is null)
        {
            return;
        }

        var declaredId = declaredChoice["declare:".Length..];
        var declaredDefinition = CardCatalog.Get(declaredId);
        player.UsedSkillsThisTurn.Add("蛊惑");
        var challengers = new List<PlayerState>();
        foreach (var other in AlivePlayersInActionOrderStartingFrom(State.CurrentPlayerId)
                     .Where(candidate => candidate.Id != player.Id)
                     .ToArray())
        {
            var doubt = await AskYesNoAsync(
                other,
                $"蛊惑：{player.Name} 声称扣置的牌是【{declaredDefinition.Name}】，是否质疑？",
                cancellationToken);
            if (doubt)
            {
                challengers.Add(other);
            }
        }

        var actualCard = State.Card(hiddenCardId);
        var actualDefinition = CardCatalog.Get(actualCard.DefinitionId);
        var genuine = actualCard.DefinitionId == declaredId;
        State.Log.Add(
            $"Player {player.Id} uses [蛊惑], declares [{declaredDefinition.Name}], actual card is [{actualDefinition.Name}], " +
            $"challengers: {challengers.Count}.");
        if (challengers.Count > 0)
        {
            if (genuine)
            {
                foreach (var challenger in challengers.Where(candidate => candidate.Alive).ToArray())
                {
                    await LoseHpAsync(challenger, 1, null, cancellationToken);
                    if (State.Winner != GameWinner.None)
                    {
                        return;
                    }
                }
            }
            else
            {
                RemoveHandCard(player, hiddenCardId);
                State.DiscardPile.Add(hiddenCardId);
                foreach (var challenger in challengers.Where(candidate => candidate.Alive).ToArray())
                {
                    await DrawCardsAsync(challenger.Id, 1, cancellationToken);
                }

                State.Log.Add("The revealed card did not match the declaration; [蛊惑] has no effect.");
                return;
            }
        }

        if (!player.Alive || State.Winner != GameWinner.None)
        {
            return;
        }

        var targets = await AskGuhuoTargetsAsync(player, declaredDefinition, cancellationToken);
        if (targets is null)
        {
            return;
        }

        var option = new PlayOption
        {
            Id = $"guhuo:{hiddenCardId}:{declaredId}",
            Kind = PlayOptionKind.UseCard,
            CardId = hiddenCardId,
            TargetIds = targets,
            Variant = $"guhuo:{declaredId}",
            CardName = declaredDefinition.Name,
            Label = $"蛊惑：声明为【{declaredDefinition.Name}】",
        };
        await ExecuteCardPlayAsync(player, option, cancellationToken);
    }

    private List<DecisionOption> BuildGuhuoDeclarationOptions(PlayerState player)
    {
        var options = new List<DecisionOption>();
        void Add(string definitionId) =>
            options.Add(new DecisionOption(
                $"declare:{definitionId}",
                $"声明为【{CardCatalog.Get(definitionId).Name}】"));

        var others = State.AlivePlayers
            .Where(candidate => candidate.Id != player.Id)
            .ToArray();
        var attackRange = DistanceCalculator.AttackRange(State, player.Id);
        if (CanUseSlashInPlayPhase(player) &&
            others.Any(candidate =>
                !IsKongchengProtected(candidate) &&
                DistanceCalculator.Distance(State, player.Id, candidate.Id) <= attackRange))
        {
            Add("sha");
            Add("huosha");
            Add("leisha");
        }

        if (player.Hp < player.MaxHp)
        {
            Add("tao");
        }

        if (!player.UsedJiuThisTurn)
        {
            Add("jiu");
        }

        Add("wuzhong");
        Add("wanjian");
        Add("nanman");
        Add("taoyuan");
        Add("wugu");
        if (others.Any(candidate => !IsKongchengProtected(candidate)))
        {
            Add("juedou");
        }

        if (others.Any(HasAnyZoneCards))
        {
            Add("guohe");
        }

        if (others.Any(candidate =>
                !IsTargetProhibited(candidate, player, CardCatalog.Get("shunshou")) &&
                HasAnyZoneCards(candidate) &&
                DistanceCalculator.Distance(State, player.Id, candidate.Id) <= 1))
        {
            Add("shunshou");
        }

        if (others.Any(candidate => candidate.Hand.Count > 0))
        {
            Add("huogong");
        }

        return options;
    }

    private async Task<int[]?> AskGuhuoTargetsAsync(
        PlayerState player,
        CardDefinition declared,
        CancellationToken cancellationToken)
    {
        PlayerState[] targets;
        switch (declared.Id)
        {
            case "sha":
            case "huosha":
            case "leisha":
            {
                var attackRange = DistanceCalculator.AttackRange(State, player.Id);
                targets = State.AlivePlayers
                    .Where(candidate =>
                        candidate.Id != player.Id &&
                        !IsKongchengProtected(candidate) &&
                        DistanceCalculator.Distance(State, player.Id, candidate.Id) <= attackRange)
                    .OrderBy(candidate => candidate.Seat)
                    .ToArray();
                break;
            }

            case "juedou":
                targets = State.AlivePlayers
                    .Where(candidate => candidate.Id != player.Id && !IsKongchengProtected(candidate))
                    .OrderBy(candidate => candidate.Seat)
                    .ToArray();
                break;

            case "guohe":
                targets = State.AlivePlayers
                    .Where(candidate => candidate.Id != player.Id && HasAnyZoneCards(candidate))
                    .OrderBy(candidate => candidate.Seat)
                    .ToArray();
                break;

            case "shunshou":
                targets = State.AlivePlayers
                    .Where(candidate =>
                        candidate.Id != player.Id &&
                        !IsTargetProhibited(candidate, player, declared) &&
                        HasAnyZoneCards(candidate) &&
                        DistanceCalculator.Distance(State, player.Id, candidate.Id) <= 1)
                    .OrderBy(candidate => candidate.Seat)
                    .ToArray();
                break;

            case "huogong":
                targets = State.AlivePlayers
                    .Where(candidate => candidate.Id != player.Id && candidate.Hand.Count > 0)
                    .OrderBy(candidate => candidate.Seat)
                    .ToArray();
                break;

            default:
                return Array.Empty<int>();
        }

        if (targets.Length == 0)
        {
            return null;
        }

        var choice = await AskChoiceAsync(
            player,
            $"蛊惑：请为声明的【{declared.Name}】选择目标",
            targets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (choice is null)
        {
            return null;
        }

        return [int.Parse(choice["target:".Length..])];
    }
}
