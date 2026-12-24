using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class PassiveSkillTests
{
    private static readonly Identity[] Identities =
    [
        Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Rebel, Identity.Renegade,
    ];

    private static List<string> TopFor(IReadOnlyList<string> p0Hand, IReadOnlyList<string> p1Hand)
    {
        var list = p0Hand.Concat(p1Hand).ToList();
        while (list.Count < 20)
        {
            list.Add("shan");
        }

        list.Add("tao"); // id 21, first draw
        list.Add("tao"); // id 22, second draw
        return list;
    }

    private static GameFixture NewScenario(
        IReadOnlyList<string> topCards,
        IReadOnlyList<string> generalIds,
        Func<int, IPlayerAgent>? agentFactory = null)
    {
        var deck = TestDecks.FromDefinitions(topCards.Concat(Enumerable.Repeat("shan", 80)).ToArray());
        return TestGames.NewGame(
            players: 5,
            deck: deck,
            identities: Identities,
            shuffleDeck: false,
            generalIds: generalIds,
            agentFactory: agentFactory);
    }

    private static RespondAgent PlayCardThenEnd(int cardId, params int[] targetIds) =>
        new(request =>
        {
            if (request is not PlayPhaseRequest play)
            {
                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
            }

            var option = play.Options.FirstOrDefault(candidate =>
                candidate.Kind == PlayOptionKind.UseCard &&
                candidate.CardId == cardId &&
                candidate.TargetIds.SequenceEqual(targetIds));
            return option is not null
                ? PlayerDecision.Option(option.Id)
                : PlayerDecision.Option(play.Options.Single(x => x.Kind == PlayOptionKind.EndPhase).Id);
        });

    [Fact]
    public async Task Wushuang_slash_requires_and_accepts_two_jinks()
    {
        RespondAgent? agent1 = null;
        var fixture = NewScenario(
            TopFor(["sha", "shan", "shan", "shan"], ["shan", "shan", "tao", "tao"]),
            ["lvbu", "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return PlayCardThenEnd(1, 1);
                }

                if (i == 1)
                {
                    agent1 = new RespondAgent(request => request is ChooseCardsRequest choose
                        ? PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray())
                        : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
                    return agent1;
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        Assert.Contains("无双", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.NotNull(agent1);
        var request = Assert.Single(agent1!.Requests.OfType<ChooseCardsRequest>());
        Assert.Equal(2, request.MinCount);
        Assert.Equal(2, request.MaxCount);
        Assert.Contains("无双", request.Prompt);
        Assert.Equal(new[] { 5, 6 }, request.CandidateCardIds.OrderBy(id => id).ToArray());
        Assert.Equal(4, state.Player(1).Hp);
        Assert.Equal(2, state.Player(1).Hand.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(5, state.DiscardPile);
        Assert.Contains(6, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Wushuang_duel_target_needs_two_slashes_and_fails_with_only_one()
    {
        var fixture = NewScenario(
            TopFor(["juedou", "shan", "shan", "shan"], ["sha", "tao", "tao", "tao"]),
            ["lvbu", "sunquan", "liubei", "caocao", "diaochan"],
            i => i == 0 ? PlayCardThenEnd(1, 1) : new PickFirstAgent());
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(4, state.Player(1).Hand.Count); // the single 杀 was insufficient, so it stays
        Assert.Contains(5, state.Player(1).Hand);
        Assert.Contains(1, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Luoyi_draws_one_fewer_and_adds_one_slash_damage_this_turn()
    {
        var fixture = NewScenario(
            TopFor(["sha", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            ["xuchu", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("裸衣"):
                            return PlayerDecision.Option("yes");
                        case PlayPhaseRequest play:
                        {
                            var option = play.Options.FirstOrDefault(candidate =>
                                candidate.Kind == PlayOptionKind.UseCard && candidate.CardId == 1);
                            return option is not null
                                ? PlayerDecision.Option(option.Id)
                                : PlayerDecision.Option(play.Options.Single(x => x.Kind == PlayOptionKind.EndPhase).Id);
                        }
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("裸衣", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(2, state.Player(1).Hp); // 1 base + 1 from 裸衣
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Contains(21, state.Player(0).Hand); // only the first of the two draw-phase cards
        Assert.DoesNotContain(22, state.Player(0).Hand);
        Assert.Equal(22, state.DrawPile[0]);
        Assert.DoesNotContain("裸衣", state.Player(0).Flags); // cleared at end of turn
    }

    [Fact]
    public async Task Tuxi_skips_drawing_and_takes_one_card_from_up_to_two_players()
    {
        var targetChoices = 0;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            ["zhangliao", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("是否放弃摸牌"):
                            return PlayerDecision.Option("yes");
                        case ChooseOptionRequest option when option.Prompt.Contains("突袭：选择一名其他角色"):
                            targetChoices++;
                            return PlayerDecision.Option(targetChoices == 1 ? "take:1" : "take:2");
                        case PlayPhaseRequest play:
                            return PlayerDecision.Option(
                                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("突袭", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(2, targetChoices);
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.Equal(3, state.Player(2).Hand.Count);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Equal(2, state.Player(0).Hand.Count(id => id is >= 5 and <= 12));
        Assert.Equal(21, state.DrawPile[0]); // no cards were drawn from the draw pile
        Assert.Equal(1, state.CurrentPlayerId);
    }

    [Fact]
    public async Task Xiaoji_draws_two_when_replacing_an_equipment_card()
    {
        var fixture = NewScenario(
            TopFor(["cixiong", "qinggang", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["sunshangxiang", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                        {
                            var option = play.Options.FirstOrDefault(candidate =>
                                candidate.Kind == PlayOptionKind.UseCard && candidate.CardId == 2);
                            return option is not null
                                ? PlayerDecision.Option(option.Id)
                                : PlayerDecision.Option(play.Options.Single(x => x.Kind == PlayOptionKind.EndPhase).Id);
                        }
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        // Put the first weapon in the equipment area before the turn starts.
        state.Player(0).Hand.Remove(1);
        state.Player(0).Equipment[EquipSlot.Weapon] = 1;
        Assert.Contains("枭姬", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(2, state.Player(0).Equipment[EquipSlot.Weapon]);
        Assert.Contains(23, state.Player(0).Hand); // two cards drawn by 枭姬
        Assert.Contains(24, state.Player(0).Hand);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Contains(1, state.DiscardPile);
    }

    [Fact]
    public async Task Tiandu_obtains_the_owners_judgment_card()
    {
        var top = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            top.Add("shan");
        }

        top.Add("sha"); // id 21: judgment card (spade, so 乐不思蜀 fails)
        top.Add("tao"); // id 22
        top.Add("tao"); // id 23
        top.Add("lebu"); // id 24: delayed trick we move into P0's judgment area
        var fixture = NewScenario(
            top,
            ["guojia", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("天妒"):
                            return PlayerDecision.Option("yes");
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.DrawPile.Remove(24);
        state.Player(0).JudgmentArea.Add(24);
        Assert.Contains("天妒", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Contains(21, state.Player(0).Hand);
        Assert.DoesNotContain(21, state.DiscardPile);
        Assert.Empty(state.Player(0).JudgmentArea);
        Assert.Contains(24, state.DiscardPile);
        Assert.Equal(4, state.Player(0).Hand.Count);
    }

    [Fact]
    public async Task Yiji_draws_two_cards_after_taking_one_damage()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["guojia", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request => request is ChooseOptionRequest option && option.Prompt.Contains("遗计")
                    ? PlayerDecision.Option("yes")
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}")));
        var state = fixture.Engine.State;
        Assert.Contains("遗计", state.Player(0).Skills);

        await fixture.Engine.DealDamageAsync(1, 0, 1);

        Assert.Equal(3, state.Player(0).Hp); // 郭嘉 + 主公 = 4 max
        Assert.Equal(6, state.Player(0).Hand.Count);
        Assert.Contains(21, state.Player(0).Hand);
        Assert.Contains(22, state.Player(0).Hand);
    }

    [Fact]
    public async Task Ganglie_judgment_makes_the_source_discard_two_cards_when_not_heart()
    {
        var top = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            top.Add("shan");
        }

        top.Add("sha"); // id 21: judgment card (spade, not heart)
        var fixture = NewScenario(
            top,
            ["xiahoudun", "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return new RespondAgent(request =>
                    {
                        if (request is ChooseOptionRequest option && option.Prompt.Contains("刚烈：是否进行判定"))
                        {
                            return PlayerDecision.Option("yes");
                        }

                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    });
                }

                if (i == 1)
                {
                    return new RespondAgent(request =>
                    {
                        switch (request)
                        {
                            case ChooseOptionRequest option when option.Prompt.Contains("刚烈"):
                                return PlayerDecision.Option("discard");
                            case ChooseCardsRequest choose:
                                return PlayerDecision.Cards(choose.CandidateCardIds.Take(2).ToArray());
                            default:
                                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                        }
                    });
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        Assert.Contains("刚烈", state.Player(0).Skills);

        await fixture.Engine.DealDamageAsync(1, 0, 1);

        Assert.Equal(4, state.Player(0).Hp);
        Assert.Equal(2, state.Player(1).Hand.Count);
        Assert.Contains(21, state.DiscardPile);
        Assert.Contains(5, state.DiscardPile);
        Assert.Contains(6, state.DiscardPile);
        Assert.Equal(4, state.Player(0).Hand.Count);
    }

    [Fact]
    public async Task Luoshen_keeps_black_judgment_cards_and_stops_on_red()
    {
        var top = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            top.Add("shan");
        }

        top.Add("sha");  // id 21: spade -> black, obtained by 洛神
        top.Add("tao");  // id 22: heart -> red, discarded; 洛神 stops
        top.Add("shan"); // id 23: normal draw after the prepare phase
        top.Add("shan"); // id 24
        var fixture = NewScenario(
            top,
            ["zhenji", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("洛神"):
                            return PlayerDecision.Option("yes");
                        case PlayPhaseRequest play:
                            return PlayerDecision.Option(
                                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("洛神", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Contains(21, state.Player(0).Hand);
        Assert.DoesNotContain(21, state.DiscardPile);
        Assert.Contains(22, state.DiscardPile);
        Assert.Contains(23, state.Player(0).Hand);
        Assert.Contains(24, state.Player(0).Hand);
        Assert.Equal(4, state.Player(0).Hand.Count);
    }
}
