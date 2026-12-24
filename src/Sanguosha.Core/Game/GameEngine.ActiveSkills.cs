using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Generals;
using Sanguosha.Core.Skills;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    private void AddActiveSkillOptions(List<PlayOption> options, PlayerState player)
    {
        foreach (var skillName in player.Skills)
        {
            if (ResolveSkill(skillName) is ActiveSkill activeSkill)
            {
                activeSkill.AddPlayOptions(this, options, player);
            }
        }

        foreach (var other in State.AlivePlayers)
        {
            if (other.Id == player.Id)
            {
                continue;
            }

            foreach (var skillName in other.Skills)
            {
                if (ResolveSkill(skillName) is ActiveSkill activeSkill)
                {
                    activeSkill.AddPlayOptionsForOtherPlayer(this, options, other, player);
                }
            }
        }

        if (HasEquipment(player, EquipSlot.Treasure, "muniu") &&
            !player.UsedSkillsThisTurn.Contains("木牛流马") &&
            player.Hand.Count > 0 &&
            player.MuniuCards.Count < 5)
        {
            options.Add(new PlayOption
            {
                Id = "skill:木牛流马",
                Kind = PlayOptionKind.UseSkill,
                SkillId = "木牛流马",
                Label = "木牛流马：将一张手牌扣置于木牛流马下，并可将其移给其他角色",
            });
        }
    }

    private Task ExecuteActiveSkillAsync(
        PlayerState player,
        PlayOption option,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(option.SkillId) &&
            ResolveSkill(option.SkillId) is ActiveSkill activeSkill)
        {
            return activeSkill.ExecuteAsync(this, player, option, cancellationToken);
        }

        foreach (var skillName in player.Skills)
        {
            if (ResolveSkill(skillName) is ActiveSkill subActiveSkill &&
                subActiveSkill.HandlesPlayOption(option))
            {
                return subActiveSkill.ExecuteAsync(this, player, option, cancellationToken);
            }
        }

        return option.SkillId switch
        {
            "木牛流马" => ExecuteMuniuAsync(player, cancellationToken),
            _ => throw new GameRuleException($"Active skill '{option.SkillId}' is not implemented."),
        };
    }

    internal async Task<PlayerState?> ChooseWoundedTargetAsync(
        PlayerState chooser,
        string prompt,
        bool requireMale,
        CancellationToken cancellationToken)
    {
        var options = State.AlivePlayers
            .Where(target =>
                target.Hp < target.MaxHp &&
                (!requireMale || !GeneralCatalog.IsFemale(target.GeneralId)))
            .OrderBy(target => target.Seat)
            .Select(target => new DecisionOption(
                $"target:{target.Id}",
                $"{target.Name}（{target.Hp}/{target.MaxHp}）"))
            .ToArray();
        if (options.Length == 0)
        {
            return null;
        }

        var choice = await AskChoiceAsync(chooser, prompt, options, cancellationToken);
        if (choice is null)
        {
            return null;
        }

        return State.Player(int.Parse(choice["target:".Length..]));
    }

    internal Task LoseHpAsync(
        PlayerState player,
        int amount,
        int? sourceId,
        CancellationToken cancellationToken) =>
        ExecuteAsync(new LoseHpAction(player.Id, amount, sourceId), cancellationToken);

    private void HealPlayer(PlayerState target, int amount) =>
        ApplyRecoverHpCore(target, amount);

    private int ApplyRecoverHpCore(PlayerState target, int amount)
    {
        if (!target.Alive || amount <= 0)
        {
            return 0;
        }

        var recovered = 0;
        var remaining = amount;
        while (remaining > 0 && target.BuquCards.Count > 0)
        {
            var removedId = target.BuquCards[^1];
            target.BuquCards.RemoveAt(target.BuquCards.Count - 1);
            State.DiscardPile.Add(removedId);
            remaining--;
            recovered++;
            State.Log.Add(
                $"Player {target.Id} removes 1 [不屈] card ({removedId}) upon healing; {target.BuquCards.Count} left.");
        }

        if (remaining > 0 && target.Hp < target.MaxHp)
        {
            var beforeHp = target.Hp;
            target.Hp = Math.Min(target.MaxHp, target.Hp + remaining);
            var delta = target.Hp - beforeHp;
            recovered += delta;
            if (delta > 0)
            {
                State.Log.Add($"Player {target.Id} recovers {delta} HP; HP now {target.Hp}.");
            }
        }

        return recovered;
    }

    internal static string SuitLabel(Suit suit) => suit switch
    {
        Suit.Spade => "黑桃",
        Suit.Heart => "红桃",
        Suit.Club => "梅花",
        Suit.Diamond => "方片",
        _ => suit.ToString(),
    };

    internal static string RankLabel(int rank) => rank switch
    {
        1 => "A",
        11 => "J",
        12 => "Q",
        13 => "K",
        _ => rank.ToString(),
    };
}
