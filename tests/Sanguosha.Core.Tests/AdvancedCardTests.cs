using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class AdvancedCardTests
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

    private static PlayerDecision EndPhase(PlayPhaseRequest request) =>
        PlayerDecision.Option(request.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);

    [Fact]
    public async Task Jiu_boosts_the_next_slash_by_one_and_is_limited_to_once_per_turn()
    {
        var top = new List<string>
        {
            "jiu", "jiu", "sha", "shan", // P0: ids 1..4
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "shan", "shan",
        };
        var jiuUsed = false;
        var shaUsed = false;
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

                if (!jiuUsed && play.Options.FirstOrDefault(option =>
                        option.Kind == PlayOptionKind.UseCard && option.CardId == 1) is { } jiuOption)
                {
                    jiuUsed = true;
                    return PlayerDecision.Option(jiuOption.Id);
                }

                if (!shaUsed && play.Options.FirstOrDefault(option =>
                        option.Kind == PlayOptionKind.UseCard &&
                        option.CardId == 3 &&
                        option.TargetIds.SequenceEqual(new[] { 1 })) is { } shaOption)
                {
                    shaUsed = true;
                    return PlayerDecision.Option(shaOption.Id);
                }

                return EndPhase(play);
            });
            return agent0;
        });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(2, state.Player(1).Hp); // 4 - (1 base + 1 from 酒)
        Assert.True(state.Player(0).UsedJiuThisTurn);
        Assert.Equal(0, state.Player(0).SlashDamageBonus);
        Assert.Equal(1, state.ShaUsesThisPlayPhase);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Equal(2, state.DiscardPile.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(3, state.DiscardPile);
        Assert.DoesNotContain(3, state.Player(0).Hand);
        Assert.Contains(2, state.Player(0).Hand);

        Assert.NotNull(agent0);
        var requests = agent0!.Requests.OfType<PlayPhaseRequest>().ToArray();
        Assert.Equal(3, requests.Length);
        Assert.Contains(requests[0].Options, option => option.Kind == PlayOptionKind.UseCard && option.CardId == 1);
        Assert.DoesNotContain(requests[1].Options, option => option.Kind == PlayOptionKind.UseCard && option.CardId == 2);
    }

    [Fact]
    public async Task Jiu_can_save_its_own_dying_owner()
    {
        var top = new List<string>
        {
            "shan", "shan", "shan", "shan", // P0
            "jiu", "shan", "shan", "shan",  // P1: id 5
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
        var agent1 = Assert.IsType<PickFirstAgent>(fixture.Agents[1]);
        var request = Assert.Single(agent1.Requests.OfType<ChooseCardsRequest>());
        Assert.Contains("濒死", request.Prompt);
        Assert.Equal(new[] { 5 }, request.CandidateCardIds);
    }

    [Fact]
    public async Task Duel_deals_damage_when_target_has_no_slash()
    {
        var top = new List<string>
        {
            "juedou", "shan", "shan", "shan", // P0
            "tao", "tao", "tao", "tao",        // P1
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "shan", "shan",
        };
        var used = false;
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

                if (!used)
                {
                    var duel = play.Options.Single(option =>
                        option.Kind == PlayOptionKind.UseCard &&
                        option.CardId == 1 &&
                        option.TargetIds.SequenceEqual(new[] { 1 }));
                    used = true;
                    return PlayerDecision.Option(duel.Id);
                }

                return EndPhase(play);
            });
            return agent0;
        });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
        Assert.Empty(Assert.IsType<PickFirstAgent>(fixture.Agents[1]).Requests);
    }

    [Fact]
    public async Task Duel_alternates_slashes_until_one_player_cannot_respond()
    {
        var top = new List<string>
        {
            "juedou", "sha", "shan", "shan", // P0: ids 1..4, sha id 2
            "sha", "tao", "tao", "tao",       // P1: id 5 sha
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "shan", "shan",
        };
        var used = false;
        RespondAgent? agent0 = null;
        RespondAgent? agent1 = null;
        var fixture = NewScenario(top, i =>
        {
            if (i == 0)
            {
                agent0 = new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play when !used:
                            used = true;
                            return PlayerDecision.Option(play.Options.Single(option =>
                                option.Kind == PlayOptionKind.UseCard &&
                                option.CardId == 1 &&
                                option.TargetIds.SequenceEqual(new[] { 1 })).Id);
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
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

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.Equal(3, state.DiscardPile.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(2, state.DiscardPile);
        Assert.Contains(5, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
        Assert.NotNull(agent0);
        Assert.NotNull(agent1);
        Assert.Contains(
            "决斗",
            Assert.Single(agent0!.Requests.OfType<ChooseCardsRequest>()).Prompt);
        Assert.Contains(
            "决斗",
            Assert.Single(agent1!.Requests.OfType<ChooseCardsRequest>()).Prompt);
    }

    [Fact]
    public async Task Guohe_discards_a_blindly_chosen_hand_card()
    {
        var top = new List<string>
        {
            "guohe", "shan", "shan", "shan", // P0
            "tao", "shan", "tao", "tao",       // P1: ids 5..8, index 1 is id 6
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "shan", "shan",
        };
        var used = false;
        ChooseTargetCardRequest? targetCardRequest = null;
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
                    case PlayPhaseRequest play when !used:
                        used = true;
                        return PlayerDecision.Option(play.Options.Single(option =>
                            option.Kind == PlayOptionKind.UseCard &&
                            option.CardId == 1 &&
                            option.TargetIds.SequenceEqual(new[] { 1 })).Id);
                    case PlayPhaseRequest play:
                        return EndPhase(play);
                    case ChooseTargetCardRequest choose:
                        targetCardRequest = choose;
                        return PlayerDecision.Option(choose.Options.Single(option => option.Id == "hand:1").Id);
                    default:
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                }
            });
            return agent0;
        });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.NotNull(targetCardRequest);
        Assert.Equal(1, targetCardRequest!.TargetPlayerId);
        Assert.Equal(4, targetCardRequest.Options.Count);
        Assert.All(targetCardRequest.Options, option =>
        {
            Assert.Equal(TargetCardZone.Hand, option.Zone);
            Assert.Null(option.CardId);
            Assert.StartsWith("hand:", option.Id);
        });

        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.DoesNotContain(6, state.Player(1).Hand);
        Assert.Contains(6, state.DiscardPile);
        Assert.Contains(1, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
        Assert.Equal(5, state.Player(0).Hand.Count);
    }

    [Fact]
    public async Task Guohe_can_target_a_public_equipment_card()
    {
        var top = new List<string>
        {
            "guohe", "shan", "shan", "shan", // P0
            "bagua", "tao", "tao", "tao",      // P1: id 5 bagua
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "shan", "shan",
        };
        var used = false;
        ChooseTargetCardRequest? targetCardRequest = null;
        var fixture = NewScenario(top, i =>
        {
            if (i != 0)
            {
                return new PickFirstAgent();
            }

            return new RespondAgent(request =>
            {
                switch (request)
                {
                    case PlayPhaseRequest play when !used:
                        used = true;
                        return PlayerDecision.Option(play.Options.Single(option =>
                            option.Kind == PlayOptionKind.UseCard &&
                            option.CardId == 1 &&
                            option.TargetIds.SequenceEqual(new[] { 1 })).Id);
                    case PlayPhaseRequest play:
                        return EndPhase(play);
                    case ChooseTargetCardRequest choose:
                        targetCardRequest = choose;
                        return PlayerDecision.Option(choose.Options.Single(option => option.Id == "equipment:Armor").Id);
                    default:
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                }
            });
        });
        var state = fixture.Engine.State;
        // Move the armor from P1's hand to the armor slot to create a public equipment target.
        Assert.True(state.Player(1).Hand.Remove(5));
        state.Player(1).Equipment[EquipSlot.Armor] = 5;

        await fixture.Engine.PlayTurnAsync();

        Assert.NotNull(targetCardRequest);
        var equipmentOption = targetCardRequest!.Options.Single(option => option.Id == "equipment:Armor");
        Assert.Equal(TargetCardZone.Equipment, equipmentOption.Zone);
        Assert.Equal(EquipSlot.Armor, equipmentOption.EquipSlot);
        Assert.Equal(5, equipmentOption.CardId);
        Assert.False(state.Player(1).Equipment.ContainsKey(EquipSlot.Armor));
        Assert.Contains(5, state.DiscardPile);
    }

    [Fact]
    public async Task Shunshou_only_targets_within_distance_one_and_gives_the_card_to_the_user()
    {
        var top = new List<string>
        {
            "shunshou", "shan", "shan", "shan", // P0
            "shan", "tao", "tao", "tao",         // P1: id 5 is the target card
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "shan", "shan",
        };
        var used = false;
        PlayPhaseRequest? firstPlay = null;
        TargetCardOption? chosenTargetCard = null;
        var fixture = NewScenario(top, i =>
        {
            if (i != 0)
            {
                return new PickFirstAgent();
            }

            return new RespondAgent(request =>
            {
                switch (request)
                {
                    case PlayPhaseRequest play when !used:
                        used = true;
                        firstPlay = play;
                        return PlayerDecision.Option(play.Options.Single(option =>
                            option.Kind == PlayOptionKind.UseCard &&
                            option.CardId == 1 &&
                            option.TargetIds.SequenceEqual(new[] { 1 })).Id);
                    case PlayPhaseRequest play:
                        return EndPhase(play);
                    case ChooseTargetCardRequest choose:
                        chosenTargetCard = choose.Options.Single(option => option.Id == "hand:0");
                        return PlayerDecision.Option(chosenTargetCard.Id);
                    case ChooseCardsRequest choose:
                        return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                    default:
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                }
            });
        });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.NotNull(firstPlay);
        var shunshouTargets = firstPlay!.Options
            .Where(option => option.Kind == PlayOptionKind.UseCard && option.CardId == 1)
            .Select(option => option.TargetIds.Single())
            .OrderBy(id => id)
            .ToArray();
        Assert.Equal(new[] { 1, 4 }, shunshouTargets);
        Assert.NotNull(chosenTargetCard);
        Assert.Null(chosenTargetCard!.CardId);
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.Contains(5, state.Player(0).Hand);
        Assert.DoesNotContain(5, state.DiscardPile);
        Assert.Contains(1, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
        Assert.Equal(5, state.Player(0).Hand.Count);
    }

    [Fact]
    public async Task Wugu_reveals_one_card_per_living_player_and_each_picks_one()
    {
        var top = new List<string>
        {
            "wugu", "shan", "shan", "shan", // P0
            "shan", "shan", "shan", "shan",
            "shan", "shan", "shan", "shan",
            "shan", "shan", "shan", "shan",
            "shan", "shan", "shan", "shan",
            "shan", "shan",
        };
        var used = false;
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
                    case PlayPhaseRequest play when !used:
                        used = true;
                        return PlayerDecision.Option(play.Options.Single(option =>
                            option.Kind == PlayOptionKind.UseCard &&
                            option.CardId == 1 &&
                            option.TargetIds.Count == 0).Id);
                    case PlayPhaseRequest play:
                        return EndPhase(play);
                    case ChooseCardsRequest choose:
                        return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                    default:
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                }
            });
            return agent0;
        });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Equal(5, state.Player(1).Hand.Count);
        Assert.Equal(5, state.Player(2).Hand.Count);
        Assert.Equal(5, state.Player(3).Hand.Count);
        Assert.Equal(5, state.Player(4).Hand.Count);
        Assert.Contains(23, state.Player(0).Hand);
        Assert.Contains(24, state.Player(1).Hand);
        Assert.Contains(25, state.Player(2).Hand);
        Assert.Contains(26, state.Player(3).Hand);
        Assert.Contains(27, state.Player(4).Hand);
        Assert.DoesNotContain(23, state.ProcessingArea);
        Assert.Empty(state.ProcessingArea);
        Assert.Equal(35, state.DrawPile.Count);
        Assert.Equal(2, state.DiscardPile.Count);
        Assert.Contains(1, state.DiscardPile);

        for (var i = 1; i <= 4; i++)
        {
            var agent = Assert.IsType<PickFirstAgent>(fixture.Agents[i]);
            var request = Assert.Single(agent.Requests.OfType<ChooseCardsRequest>());
            Assert.Contains("五谷丰登", request.Prompt);
            Assert.Equal(5 - i, request.CandidateCardIds.Count);
        }
    }
}
