using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Skills;

namespace Sanguosha.Core.Game;

public sealed partial class GameEngine
{
    private readonly Dictionary<string, Skill> _instanceSkills = new();
    private readonly HashSet<GameEventType> _instanceEventTypes = [];

    /// <summary>
    /// Registers an engine-scoped skill implementation (overrides <see cref="SkillRegistry"/> for this match).
    /// Supports trigger skills, <see cref="ActiveSkill"/>s, <see cref="RuleModifierSkill"/>s, and <see cref="ViewAsSkill"/>s.
    /// </summary>
    public void RegisterSkill(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        _instanceSkills[skill.Name] = skill;
        foreach (var eventType in skill.TriggerEvents)
        {
            _instanceEventTypes.Add(eventType);
        }
    }

    internal Skill? ResolveSkill(string skillName) =>
        _instanceSkills.TryGetValue(skillName, out var custom)
            ? custom
            : SkillRegistry.Find(skillName);

    internal IEnumerable<ViewAsSkill> GetViewAsSkills(PlayerState player)
    {
        foreach (var skillName in player.Skills)
        {
            if (ResolveSkill(skillName) is ViewAsSkill viewAs)
            {
                yield return viewAs;
            }
        }
    }

    internal ViewAsSkill? FindViewAsSkillByVariant(PlayerState player, string variant)
    {
        foreach (var viewAs in GetViewAsSkills(player))
        {
            if (string.Equals(viewAs.Variant, variant, StringComparison.Ordinal))
            {
                return viewAs;
            }
        }

        return null;
    }

    internal bool CanConvertCardForResponse(
        PlayerState player,
        CardInstance physicalCard,
        string responseCardId) =>
        GetViewAsSkills(player).Any(viewAs =>
            viewAs.CanConvertForResponse(this, player, physicalCard, responseCardId));

    internal bool IgnoresSlashDistance(PlayerState player, CardInstance physicalCard) =>
        GetViewAsSkills(player).Any(viewAs => viewAs.IgnoresSlashDistance(State, player, physicalCard));

    internal IEnumerable<RuleModifierSkill> GetRuleModifiers(PlayerState player)
    {
        foreach (var skillName in player.Skills)
        {
            if (ResolveSkill(skillName) is RuleModifierSkill modifier)
            {
                yield return modifier;
            }
        }
    }

    internal bool IgnoresSlashLimit(PlayerState player) =>
        GetRuleModifiers(player).Any(modifier => modifier.IgnoresSlashLimit(State, player));

    internal bool IgnoresTrickDistance(PlayerState player) =>
        GetRuleModifiers(player).Any(modifier => modifier.IgnoresTrickDistance(State, player));

    internal bool SkipsDiscardPhase(PlayerState player) =>
        GetRuleModifiers(player).Any(modifier => modifier.SkipsDiscardPhase(State, player));

    internal bool IsTargetProhibited(
        PlayerState target,
        PlayerState user,
        CardDefinition cardDefinition,
        Suit? cardSuit = null) =>
        GetRuleModifiers(target).Any(modifier =>
            modifier.ProhibitsTarget(State, target, user, cardDefinition, cardSuit));

    internal int GetRequiredJinksForSlash(PlayerState source, PlayerState target)
    {
        var required = source.Flags.Contains("无前") ? 2 : 1;
        foreach (var modifier in GetRuleModifiers(source))
        {
            required = Math.Max(required, modifier.GetRequiredJinksForSlash(State, source, source, target));
        }

        foreach (var modifier in GetRuleModifiers(target))
        {
            required = Math.Max(required, modifier.GetRequiredJinksForSlash(State, target, source, target));
        }

        return required;
    }

    internal int GetRequiredSlashesForDuel(PlayerState opponent, PlayerState responder)
    {
        var required = opponent.Flags.Contains("无前") ? 2 : 1;
        foreach (var modifier in GetRuleModifiers(opponent))
        {
            required = Math.Max(required, modifier.GetRequiredSlashesForDuel(State, opponent, opponent, responder));
        }

        return required;
    }

    internal bool IsImmuneToAoe(PlayerState target, string aoeDefinitionId) =>
        GetRuleModifiers(target).Any(modifier => modifier.IsImmuneToAoe(State, target, aoeDefinitionId));

    internal Suit GetEffectiveSuit(PlayerState player, Suit suit)
    {
        var effective = suit;
        foreach (var modifier in GetRuleModifiers(player))
        {
            if (modifier.ModifySuit(State, player, effective) is { } modified)
            {
                effective = modified;
            }
        }

        return effective;
    }

    internal string GetEffectiveCardDefinitionId(PlayerState player, CardInstance card)
    {
        var effective = card.DefinitionId;
        foreach (var modifier in GetRuleModifiers(player))
        {
            if (modifier.ModifyCardDefinitionId(State, player, card, effective) is { } modified)
            {
                effective = modified;
            }
        }

        return effective;
    }

    internal string? GetVirtualArmorDefinitionId(PlayerState player)
    {
        foreach (var modifier in GetRuleModifiers(player))
        {
            if (modifier.GetVirtualArmorDefinitionId(State, player) is { } virtualArmor)
            {
                return virtualArmor;
            }
        }

        return null;
    }

    internal bool IsDyingRescueProhibited(PlayerState dying, PlayerState rescuer)
    {
        foreach (var candidate in State.AlivePlayers)
        {
            if (GetRuleModifiers(candidate).Any(modifier =>
                    modifier.ProhibitsDyingRescue(State, candidate, dying, rescuer)))
            {
                return true;
            }

            if (candidate.Id == State.CurrentPlayerId &&
                candidate.Flags.Contains("极略完杀") &&
                rescuer.Id != dying.Id &&
                rescuer.Id != candidate.Id)
            {
                return true;
            }
        }

        return false;
    }

    internal async Task TriggerAsync(GameEvent gameEvent, CancellationToken cancellationToken)
    {
        var candidates = CollectTriggerCandidates(gameEvent);
        if (candidates is null)
        {
            return;
        }

        foreach (var (owner, skill, _) in candidates)
        {
            var allowDeadOwner = skill.TriggersWhenDead && ReferenceEquals(owner, gameEvent.Target);
            if ((!owner.Alive && !allowDeadOwner) || !owner.Skills.Contains(skill.Name))
            {
                continue;
            }

            if (!skill.CanTrigger(this, owner, gameEvent))
            {
                continue;
            }

            await skill.TriggerAsync(this, owner, gameEvent, cancellationToken);
            if (gameEvent.Cancel)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Synchronous trigger dispatch for legacy synchronous card-loss paths (e.g. RemoveHandCard, OnEquipmentLost).
    /// Shares the exact same registry, priority, and seat-order resolution as <see cref="TriggerAsync"/>.
    /// </summary>
    internal void TriggerSync(GameEvent gameEvent)
    {
        gameEvent.IsSynchronous = true;
        var candidates = CollectTriggerCandidates(gameEvent);
        if (candidates is null)
        {
            return;
        }

        foreach (var (owner, skill, _) in candidates)
        {
            var allowDeadOwner = skill.TriggersWhenDead && ReferenceEquals(owner, gameEvent.Target);
            if ((!owner.Alive && !allowDeadOwner) || !owner.Skills.Contains(skill.Name))
            {
                continue;
            }

            if (!skill.CanTrigger(this, owner, gameEvent))
            {
                continue;
            }

            skill.TriggerAsync(this, owner, gameEvent, CancellationToken.None).GetAwaiter().GetResult();
            if (gameEvent.Cancel)
            {
                return;
            }
        }
    }

    private List<(PlayerState Owner, Skill Skill, int SeatOrder)>? CollectTriggerCandidates(GameEvent gameEvent)
    {
        if (!SkillRegistry.HasListeners(gameEvent.Type) && !_instanceEventTypes.Contains(gameEvent.Type))
        {
            return null;
        }

        var owners = AlivePlayersInActionOrderStartingFrom(State.CurrentPlayerId).ToArray();
        List<(PlayerState Owner, Skill Skill, int SeatOrder)>? candidates = null;
        for (var seatOrder = 0; seatOrder < owners.Length; seatOrder++)
        {
            var owner = owners[seatOrder];
            foreach (var skillName in owner.Skills)
            {
                var skill = ResolveSkill(skillName);
                if (skill is null || !skill.TriggerEvents.Contains(gameEvent.Type))
                {
                    continue;
                }

                candidates ??= [];
                candidates.Add((owner, skill, seatOrder));
            }
        }

        if ((gameEvent.Type is GameEventType.Death or GameEventType.AfterDeath) &&
            gameEvent.Target is { Alive: false } deadVictim)
        {
            foreach (var skillName in deadVictim.Skills)
            {
                var skill = ResolveSkill(skillName);
                if (skill is null || !skill.TriggersWhenDead || !skill.TriggerEvents.Contains(gameEvent.Type))
                {
                    continue;
                }

                candidates ??= [];
                candidates.Add((deadVictim, skill, owners.Length));
            }
        }

        if (candidates is { Count: > 1 })
        {
            candidates.Sort(static (left, right) =>
            {
                var priorityCompare = right.Skill.Priority.CompareTo(left.Skill.Priority);
                return priorityCompare != 0 ? priorityCompare : left.SeatOrder.CompareTo(right.SeatOrder);
            });
        }

        return candidates;
    }

    /// <summary>Asks a player whether to invoke an optional skill. Cancel or "no" both mean decline.</summary>
    internal async Task<bool> AskYesNoAsync(PlayerState owner, string prompt, CancellationToken cancellationToken)
    {
        var request = new ChooseOptionRequest
        {
            PlayerId = owner.Id,
            Prompt = prompt,
            Options =
            [
                new DecisionOption("yes", "发动"),
                new DecisionOption("no", "不发动"),
            ],
            AllowCancel = true,
        };
        var decision = await _agents[owner.Id].DecideAsync(request, cancellationToken);
        if (decision.Canceled)
        {
            return false;
        }

        return decision.OptionId switch
        {
            "yes" => true,
            "no" => false,
            _ => throw new InvalidDecisionException(owner.Id, $"Expected yes/no for optional skill, got '{decision.OptionId}'."),
        };
    }

    /// <summary>Asks the player to choose one of several option ids. Cancel returns null.</summary>
    internal async Task<string?> AskChoiceAsync(
        PlayerState owner,
        string prompt,
        IReadOnlyList<DecisionOption> options,
        CancellationToken cancellationToken,
        bool allowCancel = true)
    {
        var request = new ChooseOptionRequest
        {
            PlayerId = owner.Id,
            Prompt = prompt,
            Options = options,
            AllowCancel = allowCancel,
        };
        var decision = await _agents[owner.Id].DecideAsync(request, cancellationToken);
        if (decision.Canceled)
        {
            return null;
        }

        if (string.IsNullOrEmpty(decision.OptionId) ||
            options.All(option => option.Id != decision.OptionId))
        {
            throw new InvalidDecisionException(
                owner.Id,
                $"Option '{decision.OptionId}' was not offered for: {prompt}");
        }

        return decision.OptionId;
    }
}
