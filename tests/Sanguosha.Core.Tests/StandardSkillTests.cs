using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class StandardSkillTests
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
            agentFactory: agentFactory,
            generalIds: generalIds);
    }

    private static PlayerDecision EndPhase(PlayPhaseRequest request) =>
        PlayerDecision.Option(request.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);

    [Fact]
    public async Task Fankui_takes_a_card_from_the_damage_source()
    {
        RespondAgent? agent0 = null;
        var fixture = TestGames.NewGame(
            players: 5,
            deckSize: 100,
            identities: Identities,
            shuffleDeck: false,
            generalIds: ["simayi", "sunquan", "liubei", "guanyu", "diaochan"],
            agentFactory: i =>
            {
                if (i != 0)
                {
                    return new PickFirstAgent();
                }

                agent0 = new RespondAgent(request => request switch
                {
                    ChooseOptionRequest => PlayerDecision.Option("yes"),
                    ChooseTargetCardRequest => PlayerDecision.Option("hand:0"),
                    _ => throw new InvalidOperationException($"Unexpected {request.GetType().Name}"),
                });
                return agent0;
            });
        var state = fixture.Engine.State;
        Assert.Contains("反馈", state.Player(0).Skills);
        var sourceFirstCard = state.Player(1).Hand[0];
        var hpBefore = state.Player(0).Hp;

        await fixture.Engine.DealDamageAsync(1, 0, 1);

        Assert.Equal(hpBefore - 1, state.Player(0).Hp);
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Contains(sourceFirstCard, state.Player(0).Hand);
        Assert.DoesNotContain(sourceFirstCard, state.Player(1).Hand);
        Assert.NotNull(agent0);
        Assert.Contains(agent0!.Requests.OfType<ChooseOptionRequest>(), request =>
            request.Prompt.Contains("反馈"));
        var pick = Assert.Single(agent0.Requests.OfType<ChooseTargetCardRequest>());
        Assert.Equal(1, pick.TargetPlayerId);
        Assert.All(pick.Options, option => Assert.Equal(TargetCardZone.Hand, option.Zone));
    }

    [Fact]
    public async Task Jizhi_draws_one_when_huangyueying_uses_a_normal_trick()
    {
        GameFixture? fixture = null;
        RespondAgent? agent0 = null;
        fixture = NewScenario(
            TopFor(["wuzhong", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            ["huangyueying", "sunquan", "liubei", "guanyu", "diaochan"],
            i =>
            {
                if (i != 0)
                {
                    return new PickFirstAgent();
                }

                var used = false;
                agent0 = new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play when !used && play.Options.Any(option =>
                            option.Kind == PlayOptionKind.UseCard && option.CardId == 1):
                            used = true;
                            return PlayerDecision.Option(play.Options.Single(option =>
                                option.Kind == PlayOptionKind.UseCard && option.CardId == 1).Id);
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseOptionRequest:
                            return PlayerDecision.Option("yes");
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                });
                return agent0;
            });
        var state = fixture.Engine.State;
        Assert.Contains("集智", state.Player(0).Skills);
        Assert.Contains("奇才", state.Player(0).Skills);
        Assert.Equal(4, state.Player(0).MaxHp); // 黄月英 3 + 主公 1

        await fixture.Engine.PlayTurnAsync();

        // 62 cards: 20 dealt, 2 draw phase, 2 from 无中生有, 1 from 集智.
        Assert.Equal(37, state.DrawPile.Count);
        Assert.Equal(4, state.Player(0).Hand.Count); // 4 + 2 + 2 + 1 - 1 used, then discard 4
        Assert.Equal(5, state.DiscardPile.Count);
        Assert.Contains(1, state.DiscardPile);
        Assert.NotNull(agent0);
        Assert.Contains(agent0!.Requests.OfType<ChooseOptionRequest>(), request =>
            request.Prompt.Contains("集智"));
    }

    [Fact]
    public async Task Qicai_ignores_distance_for_shunshou_and_lets_huangyueying_use_it_on_any_player()
    {
        PlayPhaseRequest? firstRequest = null;
        var fixture = NewScenario(
            TopFor(["shunshou", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            ["huangyueying", "sunquan", "liubei", "guanyu", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            firstRequest ??= play;
                            var option = play.Options.FirstOrDefault(candidate =>
                                candidate.Kind == PlayOptionKind.UseCard &&
                                candidate.CardId == 1 &&
                                candidate.TargetIds.SequenceEqual(new[] { 2 }));
                            return option is not null
                                ? PlayerDecision.Option(option.Id)
                                : EndPhase(play);
                        case ChooseTargetCardRequest choose:
                            return PlayerDecision.Option(
                                choose.Options.Single(option => option.Id == "hand:0").Id);
                        case ChooseOptionRequest:
                            return PlayerDecision.Cancel(); // decline 集智 to keep draw counts simple
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.NotNull(firstRequest);
        var targets = firstRequest!.Options
            .Where(option => option.Kind == PlayOptionKind.UseCard && option.CardId == 1)
            .Select(option => option.TargetIds.Single())
            .OrderBy(id => id)
            .ToArray();
        Assert.Equal(new[] { 1, 2, 3, 4 }, targets);
        Assert.Equal(3, state.Player(2).Hand.Count); // 顺手牵羊 took P2's first hand card (id 9)
        Assert.Contains(9, state.Player(0).Hand);
        Assert.Contains(1, state.DiscardPile);
    }

    [Fact]
    public async Task Kongcheng_hides_zhugeliang_from_slash_and_duel_when_hand_is_empty()
    {
        PlayPhaseRequest? firstRequest = null;
        var fixture = NewScenario(
            TopFor(["sha", "juedou", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            ["sunquan", "zhugeliang", "liubei", "guanyu", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            firstRequest ??= play;
                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        var cards = state.Player(1).Hand.ToArray();
        state.Player(1).Hand.Clear();
        state.DiscardPile.AddRange(cards);
        Assert.Contains("空城", state.Player(1).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.NotNull(firstRequest);
        var slashTargets = firstRequest!.Options
            .Where(option => option.Kind == PlayOptionKind.UseCard && option.CardId == 1)
            .SelectMany(option => option.TargetIds)
            .ToArray();
        Assert.NotEmpty(slashTargets);
        Assert.DoesNotContain(1, slashTargets);
        Assert.Contains(4, slashTargets); // 孙权's normal attack range reaches P4, not P2/P3

        var duelTargets = firstRequest.Options
            .Where(option => option.Kind == PlayOptionKind.UseCard && option.CardId == 2)
            .Select(option => option.TargetIds.Single())
            .OrderBy(id => id)
            .ToArray();
        Assert.Equal(new[] { 2, 3, 4 }, duelTargets);
    }

    [Fact]
    public async Task Qianxun_blocks_shunshou_and_lebu_but_not_other_tricks()
    {
        PlayPhaseRequest? firstRequest = null;
        var fixture = NewScenario(
            TopFor(["shunshou", "lebu", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            ["sunquan", "luxun", "liubei", "guanyu", "diaochan"],
            i => i == 0
                ? new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            firstRequest ??= play;
                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                })
                : new PickFirstAgent());
        var state = fixture.Engine.State;
        Assert.Contains("谦逊", state.Player(1).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.NotNull(firstRequest);
        var shunshouTargets = firstRequest!.Options
            .Where(option => option.Kind == PlayOptionKind.UseCard && option.CardId == 1)
            .Select(option => option.TargetIds.Single())
            .ToArray();
        Assert.Equal(new[] { 4 }, shunshouTargets);
        var lebuTargets = firstRequest.Options
            .Where(option => option.Kind == PlayOptionKind.UseCard && option.CardId == 2)
            .Select(option => option.TargetIds.Single())
            .OrderBy(id => id)
            .ToArray();
        Assert.Equal(new[] { 2, 3, 4 }, lebuTargets);
    }

    [Fact]
    public async Task Biyue_draws_one_card_at_finish_phase()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["tao", "tao", "tao", "tao"]),
            ["diaochan", "sunquan", "liubei", "guanyu", "caocao"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            return EndPhase(play);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        case ChooseOptionRequest:
                            return PlayerDecision.Option("yes");
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("闭月", state.Player(0).Skills);
        Assert.Equal(4, state.Player(0).MaxHp); // 貂蝉 3 + 主公 1

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(5, state.Player(0).Hand.Count); // 6 - 2 discarded + 1 from 闭月
        Assert.Equal(39, state.DrawPile.Count); // 40 after draw phase - 1 from 闭月
        Assert.Equal(2, state.DiscardPile.Count);
        var agent0 = Assert.IsType<RespondAgent>(fixture.Agents[0]);
        Assert.Contains(agent0.Requests.OfType<ChooseOptionRequest>(), request =>
            request.Prompt.Contains("闭月"));
    }
}
