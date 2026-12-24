using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class PlayPhaseTests
{
    private static readonly Identity[] Identities =
    [
        Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Rebel, Identity.Renegade,
    ];

    private static GameFixture NewScenario(
        IReadOnlyList<string> topCards,
        Func<int, IPlayerAgent>? agentFactory = null)
    {
        var definitions = topCards.Concat(Enumerable.Repeat("shan", 40)).ToArray();
        var deck = TestDecks.FromDefinitions(definitions);
        return TestGames.NewGame(
            players: 5,
            deck: deck,
            identities: Identities,
            shuffleDeck: false,
            agentFactory: agentFactory);
    }

    [Fact]
    public async Task Slash_only_targets_players_in_range_and_deals_one_damage()
    {
        var top = new List<string>
        {
            "sha", "shan", "shan", "shan", // P0
            "tao", "tao", "tao", "tao",    // P1
            "tao", "tao", "tao", "tao",    // P2
            "tao", "tao", "tao", "tao",    // P3
            "tao", "tao", "tao", "tao",    // P4
            "shan", "shan",                // P0 draws
        };
        var played = false;
        RespondAgent? agent0 = null;
        var fixture = NewScenario(top, i =>
        {
            if (i != 0)
            {
                return new PickFirstAgent();
            }

            agent0 = new RespondAgent(request =>
            {
                if (request is not PlayPhaseRequest play)
                {
                    throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                }

                if (!played)
                {
                    var option = play.Options.SingleOrDefault(candidate =>
                        candidate.Kind == PlayOptionKind.UseCard &&
                        candidate.CardId == 1 &&
                        candidate.TargetIds.SequenceEqual(new[] { 1 }));
                    if (option is not null)
                    {
                        played = true;
                        return PlayerDecision.Option(option.Id);
                    }
                }

                return PlayerDecision.Option(play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
            });
            return agent0;
        });
        var engine = fixture.Engine;
        var state = engine.State;

        await engine.PlayTurnAsync();

        Assert.NotNull(agent0);
        var playRequests = agent0!.Requests.OfType<PlayPhaseRequest>().ToArray();
        Assert.Equal(2, playRequests.Length);

        var firstUses = playRequests[0].Options.Where(option => option.Kind == PlayOptionKind.UseCard).ToArray();
        Assert.NotEmpty(firstUses);
        Assert.All(firstUses, option => Assert.Equal(1, option.CardId));
        Assert.Equal(new[] { 1, 4 }, firstUses.Select(option => option.TargetIds.Single()).OrderBy(id => id).ToArray());
        Assert.Contains(playRequests[0].Options, option => option.Kind == PlayOptionKind.EndPhase);
        Assert.DoesNotContain(playRequests[1].Options, option => option.Kind == PlayOptionKind.UseCard);

        Assert.Equal(3, state.Player(1).Hp);
        Assert.True(state.Player(1).Alive);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.DoesNotContain(1, state.Player(0).Hand);
        Assert.Empty(state.ProcessingArea);
        Assert.Equal(1, state.ShaUsesThisPlayPhase);
        Assert.Equal(1, state.TurnNumber);
        Assert.Equal(1, state.CurrentPlayerId);
        Assert.Equal(GameWinner.None, state.Winner);
    }

    [Fact]
    public async Task Slash_can_be_dodged_with_shan()
    {
        var top = new List<string>
        {
            "sha", "shan", "shan", "shan", // P0
            "shan", "tao", "tao", "tao",   // P1
            "tao", "tao", "tao", "tao",    // P2
            "tao", "tao", "tao", "tao",    // P3
            "tao", "tao", "tao", "tao",    // P4
            "shan", "shan",
        };
        var played = false;
        RespondAgent? agent0 = null;
        RespondAgent? agent1 = null;
        var fixture = NewScenario(top, i =>
        {
            if (i == 0)
            {
                agent0 = new RespondAgent(request =>
                {
                    if (request is not PlayPhaseRequest play)
                    {
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }

                    if (!played)
                    {
                        var option = play.Options.Single(candidate =>
                            candidate.Kind == PlayOptionKind.UseCard &&
                            candidate.CardId == 1 &&
                            candidate.TargetIds.SequenceEqual(new[] { 1 }));
                        played = true;
                        return PlayerDecision.Option(option.Id);
                    }

                    return PlayerDecision.Option(play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                });
                return agent0;
            }

            if (i == 1)
            {
                agent1 = new RespondAgent(request =>
                {
                    if (request is not ChooseCardsRequest choose)
                    {
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }

                    return PlayerDecision.Cards(choose.CandidateCardIds[0]);
                });
                return agent1;
            }

            return new PickFirstAgent();
        });
        var state = fixture.Engine.State;
        var jinkId = 5; // P1's first hand card

        await fixture.Engine.PlayTurnAsync();

        Assert.NotNull(agent1);
        var response = Assert.Single(agent1!.Requests.OfType<ChooseCardsRequest>());
        Assert.Equal(new[] { jinkId }, response.CandidateCardIds);
        Assert.True(response.AllowCancel);
        Assert.Contains("闪", response.Prompt);

        Assert.Equal(4, state.Player(1).Hp);
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.DoesNotContain(jinkId, state.Player(1).Hand);
        Assert.Contains(jinkId, state.DiscardPile);
        Assert.Contains(1, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
        Assert.NotNull(agent0);
        Assert.Equal(2, agent0!.Requests.OfType<PlayPhaseRequest>().Count());
    }

    [Fact]
    public async Task Equipping_weapon_extends_attack_range()
    {
        var top = new List<string>
        {
            "cixiong", "sha", "shan", "shan", // P0
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "shan", "shan",
        };
        RespondAgent? agent0 = null;
        var turnStep = 0;
        var fixture = NewScenario(top, i =>
        {
            if (i != 0)
            {
                return new PickFirstAgent();
            }

            agent0 = new RespondAgent(request =>
            {
                if (request is not PlayPhaseRequest play)
                {
                    throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                }

                if (turnStep++ == 0)
                {
                    var equip = play.Options.Single(option =>
                        option.Kind == PlayOptionKind.UseCard &&
                        option.CardId == 1 &&
                        option.TargetIds.Count == 0);
                    return PlayerDecision.Option(equip.Id);
                }

                return PlayerDecision.Option(play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
            });
            return agent0;
        });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.NotNull(agent0);
        var requests = agent0!.Requests.OfType<PlayPhaseRequest>().ToArray();
        Assert.Equal(2, requests.Length);
        Assert.Equal(new[] { 1, 4 }, UseTargets(requests[0], 2).ToArray());
        Assert.Equal(new[] { 1, 2, 3, 4 }, UseTargets(requests[1], 2).ToArray());

        Assert.Equal(1, state.Player(0).Equipment[EquipSlot.Weapon]);
        Assert.Equal(2, DistanceCalculator.AttackRange(state, 0));
        Assert.DoesNotContain(1, state.Player(0).Hand);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Equal(0, state.ShaUsesThisPlayPhase);
    }

    private static IEnumerable<int> UseTargets(PlayPhaseRequest request, int cardId) =>
        request.Options
            .Where(option => option.Kind == PlayOptionKind.UseCard && option.CardId == cardId)
            .Select(option => option.TargetIds.Single());

    [Fact]
    public async Task Offensive_horse_reduces_distance_and_extends_slash_reach()
    {
        var top = new List<string>
        {
            "chitu", "sha", "shan", "shan", // P0
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "shan", "shan",
        };
        var step = 0;
        var fixture = NewScenario(top, i => i != 0
            ? new PickFirstAgent()
            : new RespondAgent(request =>
            {
                if (request is not PlayPhaseRequest play)
                {
                    throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                }

                if (step++ == 0)
                {
                    var equip = play.Options.Single(option =>
                        option.Kind == PlayOptionKind.UseCard &&
                        option.CardId == 1 &&
                        option.TargetIds.Count == 0);
                    return PlayerDecision.Option(equip.Id);
                }

                return PlayerDecision.Option(play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
            }));
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(1, state.Player(0).Equipment[EquipSlot.OffensiveHorse]);
        Assert.Equal(1, DistanceCalculator.Distance(state, 0, 2));
        Assert.Equal(1, DistanceCalculator.Distance(state, 0, 3));
        Assert.Equal(1, state.CurrentPlayerId);
        Assert.Equal(state.Player(1).MaxHp, state.Player(1).Hp);
    }

    [Fact]
    public async Task Tao_heals_a_wounded_player()
    {
        var top = new List<string>
        {
            "tao", "shan", "shan", "shan", // P0
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "shan", "shan",
        };
        var usedTao = false;
        RespondAgent? agent0 = null;
        var fixture = NewScenario(top, i =>
        {
            if (i != 0)
            {
                return new PickFirstAgent();
            }

            agent0 = new RespondAgent(request =>
            {
                switch (request)
                {
                    case PlayPhaseRequest play when !usedTao && play.Options.FirstOrDefault(option =>
                        option.Kind == PlayOptionKind.UseCard && option.CardId == 1) is { } option:
                        usedTao = true;
                        return PlayerDecision.Option(option.Id);
                    case PlayPhaseRequest play:
                        return PlayerDecision.Option(play.Options.Single(entry => entry.Kind == PlayOptionKind.EndPhase).Id);
                    case ChooseCardsRequest choose:
                        return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                    default:
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                }
            });
            return agent0;
        });
        var state = fixture.Engine.State;
        state.Player(0).Hp = 3;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(0).Hp);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.DoesNotContain(1, state.Player(0).Hand);
        Assert.NotNull(agent0);
        var playRequests = agent0!.Requests.OfType<PlayPhaseRequest>().ToArray();
        Assert.Contains(playRequests[0].Options, option => option.Kind == PlayOptionKind.UseCard && option.CardId == 1);
    }

    [Fact]
    public async Task Dying_player_is_saved_by_own_tao()
    {
        var top = new List<string>
        {
            "shan", "shan", "shan", "shan", // P0
            "tao", "shan", "shan", "shan",  // P1
            "shan", "shan", "shan", "shan",
            "shan", "shan", "shan", "shan",
            "shan", "shan", "shan", "shan",
            "shan", "shan",
        };
        var fixture = NewScenario(top);
        var state = fixture.Engine.State;
        state.Player(1).Hp = 1;

        await fixture.Engine.DealDamageAsync(0, 1, 1);

        Assert.True(state.Player(1).Alive);
        Assert.Equal(1, state.Player(1).Hp);
        Assert.DoesNotContain(5, state.Player(1).Hand);
        Assert.Contains(5, state.DiscardPile);
        Assert.Equal(GameWinner.None, state.Winner);
        var agent1 = Assert.IsType<PickFirstAgent>(fixture.Agents[1]);
        var request = Assert.Single(agent1.Requests.OfType<ChooseCardsRequest>());
        Assert.Contains("濒死", request.Prompt);
        Assert.Equal(new[] { 5 }, request.CandidateCardIds);
    }

    [Fact]
    public async Task Killing_rebel_reveals_identity_and_rewards_killer_with_three_cards()
    {
        var fixture = NewScenario(new List<string> { "shan", "shan", "shan", "shan" });
        var state = fixture.Engine.State;
        state.Player(2).Hp = 1;
        var handBefore = state.Player(0).Hand.Count;
        var victimHand = state.Player(2).Hand.ToArray();

        await fixture.Engine.DealDamageAsync(0, 2, 1);

        Assert.False(state.Player(2).Alive);
        Assert.True(state.Player(2).IdentityRevealed);
        Assert.Empty(state.Player(2).Hand);
        Assert.All(victimHand, cardId => Assert.Contains(cardId, state.DiscardPile));
        Assert.Equal(handBefore + 3, state.Player(0).Hand.Count);
        Assert.Equal(GameWinner.None, state.Winner);
        Assert.DoesNotContain(state.AlivePlayers, player => player.Id == 2);
    }

    [Fact]
    public async Task Lord_killing_loyalist_discards_all_hand_and_equipment()
    {
        var fixture = NewScenario(new List<string> { "shan", "shan", "shan", "shan" });
        var state = fixture.Engine.State;
        state.Player(1).Hp = 1;
        var lordHand = state.Player(0).Hand.ToArray();
        Assert.NotEmpty(lordHand);

        await fixture.Engine.DealDamageAsync(0, 1, 1);

        Assert.False(state.Player(1).Alive);
        Assert.Empty(state.Player(0).Hand);
        Assert.All(lordHand, cardId => Assert.Contains(cardId, state.DiscardPile));
        Assert.Equal(GameWinner.None, state.Winner);
    }

    [Fact]
    public async Task Lord_side_wins_when_all_rebels_and_renegade_are_dead()
    {
        var fixture = NewScenario(new List<string> { "shan", "shan", "shan", "shan" });
        var engine = fixture.Engine;
        var state = engine.State;

        await engine.DealDamageAsync(0, 2, 10);
        Assert.Equal(GameWinner.None, state.Winner);
        await engine.DealDamageAsync(0, 3, 10);
        Assert.Equal(GameWinner.None, state.Winner);
        await engine.DealDamageAsync(0, 4, 10);

        Assert.Equal(GameWinner.LordSide, state.Winner);
        Assert.True(state.Lord.Alive);
        Assert.True(state.Player(1).Alive);
    }

    [Fact]
    public async Task Renegade_wins_if_only_renegade_remains_after_lord_dies()
    {
        var fixture = NewScenario(new List<string> { "shan", "shan", "shan", "shan" });
        var engine = fixture.Engine;
        var state = engine.State;
        state.Player(1).Alive = false;
        state.Player(2).Alive = false;
        state.Player(3).Alive = false;
        state.Player(0).Hp = 1;

        await engine.DealDamageAsync(4, 0, 1);

        Assert.False(state.Player(0).Alive);
        Assert.Equal(GameWinner.Renegade, state.Winner);
    }

    [Fact]
    public async Task Rebels_win_when_lord_dies_and_more_than_renegade_survive()
    {
        var fixture = NewScenario(new List<string> { "shan", "shan", "shan", "shan" });
        var engine = fixture.Engine;
        var state = engine.State;
        state.Player(1).Alive = false;
        state.Player(3).Alive = false;
        state.Player(0).Hp = 1;

        await engine.DealDamageAsync(2, 0, 1);

        Assert.False(state.Player(0).Alive);
        Assert.Equal(GameWinner.RebelSide, state.Winner);
        Assert.True(state.Player(2).Alive);
        Assert.True(state.Player(4).Alive);
    }

    [Fact]
    public async Task Wuzhong_draws_two_cards_and_goes_to_discard()
    {
        var top = new List<string>
        {
            "wuzhong", "shan", "shan", "shan", // P0
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "shan", "shan",
        };
        var used = false;
        var fixture = NewScenario(top, i => i != 0
            ? new PickFirstAgent()
            : new RespondAgent(request =>
            {
                switch (request)
                {
                    case PlayPhaseRequest play when !used && play.Options.Any(option =>
                        option.Kind == PlayOptionKind.UseCard && option.CardId == 1):
                        used = true;
                        return PlayerDecision.Option(play.Options.Single(option =>
                            option.Kind == PlayOptionKind.UseCard && option.CardId == 1).Id);
                    case PlayPhaseRequest play:
                        return PlayerDecision.Option(play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                    case ChooseCardsRequest choose:
                        return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                    default:
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                }
            }));
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        // 62 total cards: 20 dealt, 2 turn-draw, 2 from 无中生有.
        Assert.Equal(38, state.DrawPile.Count);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Equal(3, state.DiscardPile.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.DoesNotContain(1, state.Player(0).Hand);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Wanjian_requires_shan_from_every_other_player()
    {
        var top = new List<string>
        {
            "wanjian", "shan", "shan", "shan", // P0
            "shan", "tao", "tao", "tao",       // P1
            "tao", "tao", "tao", "tao",        // P2
            "shan", "tao", "tao", "tao",       // P3
            "tao", "tao", "tao", "tao",        // P4
            "shan", "shan",
        };
        var used = false;
        RespondAgent? agent1 = null;
        RespondAgent? agent3 = null;
        var fixture = NewScenario(top, i =>
        {
            if (i == 0)
            {
                return new RespondAgent(request =>
                {
                    if (request is not PlayPhaseRequest play)
                    {
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }

                    if (!used && play.Options.Any(option =>
                            option.Kind == PlayOptionKind.UseCard && option.CardId == 1))
                    {
                        used = true;
                        return PlayerDecision.Option(play.Options.Single(option =>
                            option.Kind == PlayOptionKind.UseCard && option.CardId == 1).Id);
                    }

                    return PlayerDecision.Option(play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                });
            }

            if (i is 1 or 3)
            {
                var agent = new RespondAgent(request =>
                {
                    if (request is not ChooseCardsRequest choose)
                    {
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }

                    return PlayerDecision.Cards(choose.CandidateCardIds[0]);
                });
                if (i == 1)
                {
                    agent1 = agent;
                }
                else
                {
                    agent3 = agent;
                }

                return agent;
            }

            return new PickFirstAgent();
        });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(1).Hp);
        Assert.Equal(3, state.Player(2).Hp);
        Assert.Equal(4, state.Player(3).Hp);
        Assert.Equal(2, state.Player(4).Hp);
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.Equal(3, state.Player(3).Hand.Count);
        Assert.Equal(3, state.DiscardPile.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(5, state.DiscardPile);
        Assert.Contains(13, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);

        Assert.NotNull(agent1);
        Assert.NotNull(agent3);
        Assert.Contains("万箭齐发", Assert.Single(agent1!.Requests.OfType<ChooseCardsRequest>()).Prompt);
        Assert.Contains("万箭齐发", Assert.Single(agent3!.Requests.OfType<ChooseCardsRequest>()).Prompt);
    }

    [Fact]
    public async Task Nanman_can_be_answered_with_slash()
    {
        var top = new List<string>
        {
            "nanman", "shan", "shan", "shan", // P0
            "sha", "tao", "tao", "tao",        // P1
            "tao", "tao", "tao", "tao",        // P2
            "tao", "tao", "tao", "tao",        // P3
            "tao", "tao", "tao", "tao",        // P4
            "shan", "shan",
        };
        var used = false;
        RespondAgent? agent1 = null;
        var fixture = NewScenario(top, i =>
        {
            if (i == 0)
            {
                return new RespondAgent(request =>
                {
                    if (request is not PlayPhaseRequest play)
                    {
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }

                    if (!used && play.Options.Any(option =>
                            option.Kind == PlayOptionKind.UseCard && option.CardId == 1))
                    {
                        used = true;
                        return PlayerDecision.Option(play.Options.Single(option =>
                            option.Kind == PlayOptionKind.UseCard && option.CardId == 1).Id);
                    }

                    return PlayerDecision.Option(play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                });
            }

            if (i == 1)
            {
                agent1 = new RespondAgent(request =>
                {
                    if (request is not ChooseCardsRequest choose)
                    {
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }

                    return PlayerDecision.Cards(choose.CandidateCardIds[0]);
                });
                return agent1;
            }

            return new PickFirstAgent();
        });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(4, state.Player(1).Hp);
        Assert.Equal(3, state.Player(2).Hp);
        Assert.Equal(4, state.Player(3).Hp); // 关羽(武圣) converts a red 桃 into 杀 to answer 南蛮
        Assert.Equal(2, state.Player(4).Hp);
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.Equal(3, state.Player(3).Hand.Count);
        Assert.Equal(3, state.DiscardPile.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(5, state.DiscardPile);
        Assert.Contains(14, state.DiscardPile);
        Assert.NotNull(agent1);
        var response = Assert.Single(agent1!.Requests.OfType<ChooseCardsRequest>());
        Assert.Contains("南蛮入侵", response.Prompt);
        Assert.Contains("杀", response.Prompt);
    }

    [Fact]
    public async Task Taoyuan_heals_every_wounded_player_by_one()
    {
        var top = new List<string>
        {
            "taoyuan", "shan", "shan", "shan", // P0
            "shan", "shan", "shan", "shan",
            "shan", "shan", "shan", "shan",
            "shan", "shan", "shan", "shan",
            "shan", "shan", "shan", "shan",
            "shan", "shan",
        };
        var used = false;
        var fixture = NewScenario(top, i => i != 0
            ? new PickFirstAgent()
            : new RespondAgent(request =>
            {
                if (request is not PlayPhaseRequest play)
                {
                    throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                }

                if (!used && play.Options.Any(option =>
                        option.Kind == PlayOptionKind.UseCard && option.CardId == 1))
                {
                    used = true;
                    return PlayerDecision.Option(play.Options.Single(option =>
                        option.Kind == PlayOptionKind.UseCard && option.CardId == 1).Id);
                }

                return PlayerDecision.Option(play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
            }));
        var state = fixture.Engine.State;
        state.Player(1).Hp = 3;
        state.Player(2).Hp = 2;
        state.Player(4).Hp = 1;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(5, state.Player(0).Hp);
        Assert.Equal(4, state.Player(1).Hp);
        Assert.Equal(3, state.Player(2).Hp);
        Assert.Equal(4, state.Player(3).Hp);
        Assert.Equal(2, state.Player(4).Hp);
        Assert.Contains(1, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
    }
}
