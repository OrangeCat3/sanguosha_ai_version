using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class ConversionSkillTests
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
            list.Add("tao");
        }

        list.Add("shan");
        list.Add("shan");
        return list;
    }

    private static GameFixture NewScenario(
        IReadOnlyList<string> topCards,
        IReadOnlyList<string> generalIds,
        Func<int, IPlayerAgent>? agentFactory = null)
    {
        var definitions = topCards.Concat(Enumerable.Repeat("shan", 40)).ToArray();
        var deck = TestDecks.FromDefinitions(definitions);
        return TestGames.NewGame(
            players: 5,
            deck: deck,
            identities: Identities,
            shuffleDeck: false,
            generalIds: generalIds,
            agentFactory: agentFactory);
    }

    private static PlayerDecision EndPhase(PlayPhaseRequest request) =>
        PlayerDecision.Option(request.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);

    private static RespondAgent PlaySlashThenEnd(int cardId, int targetId) =>
        new(request =>
        {
            if (request is not PlayPhaseRequest play)
            {
                throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
            }

            var option = play.Options.FirstOrDefault(candidate =>
                candidate.Kind == PlayOptionKind.UseCard &&
                candidate.CardId == cardId &&
                candidate.TargetIds.SequenceEqual(new[] { targetId }));
            return option is not null ? PlayerDecision.Option(option.Id) : EndPhase(play);
        });

    [Fact]
    public async Task Wusheng_uses_a_red_card_as_slash_in_play_phase()
    {
        PlayPhaseRequest? firstPlay = null;
        RespondAgent? agent0 = null;
        var fixture = NewScenario(
            TopFor(["tao", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            ["guanyu", "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i != 0)
                {
                    return new PickFirstAgent();
                }

                var played = false;
                agent0 = new RespondAgent(request =>
                {
                    if (request is not PlayPhaseRequest play)
                    {
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }

                    firstPlay ??= play;
                    if (!played)
                    {
                        var option = play.Options.FirstOrDefault(candidate =>
                            candidate.Kind == PlayOptionKind.UseCard &&
                            candidate.Variant == "wusheng" &&
                            candidate.CardId == 2 &&
                            candidate.TargetIds.SequenceEqual(new[] { 1 }));
                        if (option is not null)
                        {
                            played = true;
                            return PlayerDecision.Option(option.Id);
                        }
                    }

                    return EndPhase(play);
                });
                return agent0;
            });
        var state = fixture.Engine.State;
        Assert.Contains("武圣", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.NotNull(firstPlay);
        Assert.Contains(firstPlay!.Options, option =>
            option.Kind == PlayOptionKind.UseCard &&
            option.Variant == "wusheng" &&
            option.CardId == 2 &&
            option.TargetIds.SequenceEqual(new[] { 1 }));
        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(1, state.ShaUsesThisPlayPhase);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.DoesNotContain(2, state.Player(0).Hand);
        Assert.Contains(2, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
        Assert.NotNull(agent0);
    }

    [Fact]
    public async Task Longdan_uses_a_shan_as_slash_in_play_phase()
    {
        PlayPhaseRequest? firstPlay = null;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            ["zhaoyun", "sunquan", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i != 0)
                {
                    return new PickFirstAgent();
                }

                var played = false;
                return new RespondAgent(request =>
                {
                    if (request is not PlayPhaseRequest play)
                    {
                        throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }

                    firstPlay ??= play;
                    if (!played)
                    {
                        var option = play.Options.FirstOrDefault(candidate =>
                            candidate.Kind == PlayOptionKind.UseCard &&
                            candidate.Variant == "longdan" &&
                            candidate.CardId == 1 &&
                            candidate.TargetIds.SequenceEqual(new[] { 1 }));
                        if (option is not null)
                        {
                            played = true;
                            return PlayerDecision.Option(option.Id);
                        }
                    }

                    return EndPhase(play);
                });
            });
        var state = fixture.Engine.State;
        Assert.Contains("龙胆", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.NotNull(firstPlay);
        Assert.Contains(firstPlay!.Options, option =>
            option.Kind == PlayOptionKind.UseCard &&
            option.Variant == "longdan" &&
            option.CardId == 1 &&
            option.TargetIds.SequenceEqual(new[] { 1 }));
        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(1, state.ShaUsesThisPlayPhase);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Longdan_can_use_a_slash_as_shan_when_responding()
    {
        RespondAgent? agent1 = null;
        var fixture = NewScenario(
            TopFor(["sha", "shan", "shan", "shan"], ["sha", "tao", "tao", "tao"]),
            ["sunquan", "zhaoyun", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return PlaySlashThenEnd(1, 1);
                }

                if (i == 1)
                {
                    agent1 = new RespondAgent(request => request is ChooseCardsRequest choose
                        ? PlayerDecision.Cards(choose.CandidateCardIds[0])
                        : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
                    return agent1;
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.NotNull(agent1);
        var request = Assert.Single(agent1!.Requests.OfType<ChooseCardsRequest>());
        Assert.Contains("闪", request.Prompt);
        Assert.Contains(5, request.CandidateCardIds); // P1's 杀 is usable as 闪 via 龙胆
        Assert.Equal(4, state.Player(1).Hp);
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.DoesNotContain(5, state.Player(1).Hand);
        Assert.Contains(5, state.DiscardPile);
        Assert.Contains(1, state.DiscardPile);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Qingguo_uses_black_cards_as_shan_when_responding()
    {
        RespondAgent? agent1 = null;
        var fixture = NewScenario(
            TopFor(["sha", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            ["sunquan", "zhenji", "liubei", "caocao", "diaochan"],
            i =>
            {
                if (i == 0)
                {
                    return PlaySlashThenEnd(1, 1);
                }

                if (i == 1)
                {
                    agent1 = new RespondAgent(request => request is ChooseCardsRequest choose
                        ? PlayerDecision.Cards(choose.CandidateCardIds[0])
                        : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
                    return agent1;
                }

                return new PickFirstAgent();
            });
        var state = fixture.Engine.State;
        Assert.Contains("倾国", state.Player(1).Skills);
        var hpBefore = state.Player(1).Hp;

        await fixture.Engine.PlayTurnAsync();

        Assert.NotNull(agent1);
        var request = Assert.Single(agent1!.Requests.OfType<ChooseCardsRequest>());
        Assert.Equal(new[] { 5, 7 }, request.CandidateCardIds.OrderBy(id => id).ToArray()); // black 手牌
        Assert.Equal(hpBefore, state.Player(1).Hp);
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.Contains(5, state.DiscardPile);
    }

    [Fact]
    public async Task Qixi_uses_a_black_card_as_guohe()
    {
        PlayPhaseRequest? firstPlay = null;
        var used = false;
        var fixture = NewScenario(
            TopFor(["tao", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            ["ganning", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            firstPlay ??= play;
                            if (!used)
                            {
                                var option = play.Options.FirstOrDefault(candidate =>
                                    candidate.Kind == PlayOptionKind.UseCard &&
                                    candidate.Variant == "qixi" &&
                                    candidate.CardId == 1 &&
                                    candidate.TargetIds.SequenceEqual(new[] { 1 }));
                                if (option is not null)
                                {
                                    used = true;
                                    return PlayerDecision.Option(option.Id);
                                }
                            }

                            return EndPhase(play);
                        case ChooseTargetCardRequest choose:
                            return PlayerDecision.Option(choose.Options.Single(option => option.Id == "hand:0").Id);
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("奇袭", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.NotNull(firstPlay);
        Assert.Contains(firstPlay!.Options, option =>
            option.Kind == PlayOptionKind.UseCard &&
            option.Variant == "qixi" &&
            option.CardId == 1 &&
            option.TargetIds.SequenceEqual(new[] { 1 }));
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.DoesNotContain(5, state.Player(1).Hand);
        Assert.Contains(5, state.DiscardPile);
        Assert.Contains(1, state.DiscardPile);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Guose_uses_a_diamond_card_as_lebu()
    {
        PlayPhaseRequest? firstPlay = null;
        var used = false;
        var fixture = NewScenario(
            TopFor(["tao", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            ["daqiao", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            firstPlay ??= play;
                            if (!used)
                            {
                                var option = play.Options.FirstOrDefault(candidate =>
                                    candidate.Kind == PlayOptionKind.UseCard &&
                                    candidate.Variant == "guose" &&
                                    candidate.CardId == 4 &&
                                    candidate.TargetIds.SequenceEqual(new[] { 1 }));
                                if (option is not null)
                                {
                                    used = true;
                                    return PlayerDecision.Option(option.Id);
                                }
                            }

                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("国色", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.NotNull(firstPlay);
        Assert.Contains(firstPlay!.Options, option =>
            option.Kind == PlayOptionKind.UseCard &&
            option.Variant == "guose" &&
            option.CardId == 4 &&
            option.TargetIds.SequenceEqual(new[] { 1 }));
        Assert.Equal(new[] { 4 }, state.Player(1).JudgmentArea.ToArray());
        Assert.DoesNotContain(4, state.Player(0).Hand);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Jijiu_lets_huatuo_use_a_red_card_as_peach_outside_his_turn()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["sunquan", "huatuo", "liubei", "caocao", "diaochan"]);
        var state = fixture.Engine.State;
        Assert.Contains("急救", state.Player(1).Skills);
        state.Player(0).Hp = 1;

        await fixture.Engine.DealDamageAsync(2, 0, 1);

        Assert.True(state.Player(0).Alive);
        Assert.Equal(1, state.Player(0).Hp);
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.DoesNotContain(6, state.Player(1).Hand);
        Assert.Contains(6, state.DiscardPile); // heart 闪 used as 桃 through 急救
        Assert.Equal(0, state.CurrentPlayerId); // 华佗 is outside his own turn
        var agent1 = Assert.IsType<PickFirstAgent>(fixture.Agents[1]);
        var request = Assert.Single(agent1.Requests.OfType<ChooseCardsRequest>());
        Assert.Equal(new[] { 6, 8 }, request.CandidateCardIds.OrderBy(id => id).ToArray());
    }
}
