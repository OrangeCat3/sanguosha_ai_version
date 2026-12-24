using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class SkillTests
{
    private static readonly Identity[] Identities =
    [
        Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Rebel, Identity.Renegade,
    ];

    [Fact]
    public async Task Jianxiong_obtains_the_card_that_caused_damage_when_accepted()
    {
        RespondAgent? agent0 = null;
        var fixture = TestGames.NewGame(
            players: 5,
            deckSize: 100,
            identities: Identities,
            shuffleDeck: false,
            generalIds: ["caocao", "sunquan", "liubei", "guanyu", "diaochan"],
            agentFactory: i =>
            {
                if (i != 0)
                {
                    return new PickFirstAgent();
                }

                agent0 = new RespondAgent(request => request is ChooseOptionRequest
                    ? PlayerDecision.Option("yes")
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}"));
                return agent0;
            });
        var state = fixture.Engine.State;
        Assert.Contains("奸雄", state.Player(0).Skills);
        var hpBefore = state.Player(0).Hp;
        // Card 1 (杀) was in P0's hand; pretend P1 used it and it is still being resolved.
        Assert.True(state.Player(0).Hand.Remove(1));
        state.ProcessingArea.Add(1);

        await fixture.Engine.DealDamageAsync(1, 0, 1, causingCardId: 1);

        Assert.Equal(hpBefore - 1, state.Player(0).Hp);
        Assert.Contains(1, state.Player(0).Hand);
        Assert.DoesNotContain(1, state.ProcessingArea);
        Assert.NotNull(agent0);
        var request = Assert.IsType<ChooseOptionRequest>(Assert.Single(agent0!.Requests));
        Assert.Contains("奸雄", request.Prompt);
        Assert.Equal(new[] { "yes", "no" }, request.Options.Select(option => option.Id).ToArray());
    }

    [Fact]
    public async Task Jianxiong_can_be_declined_and_leaves_the_card_in_processing()
    {
        var fixture = TestGames.NewGame(
            players: 5,
            deckSize: 100,
            identities: Identities,
            shuffleDeck: false,
            generalIds: ["caocao", "sunquan", "liubei", "guanyu", "diaochan"]);
        var state = fixture.Engine.State;
        Assert.True(state.Player(0).Hand.Remove(1));
        state.ProcessingArea.Add(1);

        await fixture.Engine.DealDamageAsync(1, 0, 1, causingCardId: 1);

        Assert.DoesNotContain(1, state.Player(0).Hand);
        Assert.Contains(1, state.ProcessingArea);
        var agent0 = Assert.IsType<PickFirstAgent>(fixture.Agents[0]);
        var request = Assert.Single(agent0.Requests.OfType<ChooseOptionRequest>());
        Assert.Contains("奸雄", request.Prompt);
    }

    [Fact]
    public async Task Jianxiong_is_not_offered_without_a_causing_card()
    {
        var fixture = TestGames.NewGame(
            players: 5,
            deckSize: 100,
            identities: Identities,
            generalIds: ["caocao", "sunquan", "liubei", "guanyu", "diaochan"]);
        var state = fixture.Engine.State;

        await fixture.Engine.DealDamageAsync(1, 0, 1);

        var agent0 = Assert.IsType<PickFirstAgent>(fixture.Agents[0]);
        Assert.Empty(agent0.Requests);
        Assert.Equal(4, state.Player(0).Hp);
    }

    [Fact]
    public async Task Paoxiao_allows_multiple_slashes_in_one_play_phase()
    {
        var top = new List<string>
        {
            "sha", "sha", "shan", "shan", // P0 张飞
            "tao", "tao", "tao", "tao",   // P1 孙权
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "tao", "tao", "tao", "tao",
            "shan", "shan",
        };
        var deck = TestDecks.FromDefinitions(top.Concat(Enumerable.Repeat("shan", 40)).ToArray());
        RespondAgent? agent0 = null;
        var fixture = TestGames.NewGame(
            players: 5,
            deck: deck,
            identities: Identities,
            shuffleDeck: false,
            generalIds: ["zhangfei", "sunquan", "liubei", "guanyu", "diaochan"],
            agentFactory: i =>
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

                    var option = play.Options.FirstOrDefault(entry => entry.Kind == PlayOptionKind.UseCard);
                    return option is not null
                        ? PlayerDecision.Option(option.Id)
                        : PlayerDecision.Option(play.Options.Single(entry => entry.Kind == PlayOptionKind.EndPhase).Id);
                });
                return agent0;
            });
        var state = fixture.Engine.State;
        Assert.Contains("咆哮", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(2, state.ShaUsesThisPlayPhase);
        Assert.Equal(2, state.Player(1).Hp);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Equal(2, state.DiscardPile.Count(cardId => state.Card(cardId).DefinitionId == "sha"));
        Assert.NotNull(agent0);
        Assert.Equal(3, agent0!.Requests.OfType<PlayPhaseRequest>().Count());
    }

    [Fact]
    public void Mashu_reduces_distance_from_the_owner_to_other_players()
    {
        var fixture = TestGames.NewGame(
            players: 5,
            deckSize: 100,
            identities: Identities,
            generalIds: ["machao", "sunquan", "liubei", "guanyu", "diaochan"]);
        var state = fixture.Engine.State;

        Assert.Contains("马术", state.Player(0).Skills);
        Assert.Equal(2, DistanceCalculator.SeatDistance(state, 0, 2));
        Assert.Equal(1, DistanceCalculator.Distance(state, 0, 2));
        Assert.Equal(1, DistanceCalculator.Distance(state, 0, 3));
        Assert.Equal(1, DistanceCalculator.Distance(state, 1, 0));
    }

    [Fact]
    public async Task Yingzi_draws_one_extra_card_in_draw_phase()
    {
        var fixture = TestGames.NewGame(
            players: 5,
            deckSize: 100,
            identities: Identities,
            generalIds: ["zhouyu", "sunquan", "liubei", "guanyu", "diaochan"]);
        var engine = fixture.Engine;
        var state = engine.State;
        Assert.Contains("英姿", state.Player(0).Skills);
        Assert.Equal(4, state.Player(0).MaxHp); // 周瑜 3 + 主公 1

        await engine.PlayTurnAsync();

        Assert.Equal(77, state.DrawPile.Count);
        Assert.Equal(4, state.Player(0).Hand.Count);
        Assert.Equal(3, state.DiscardPile.Count);
        var agent0 = Assert.IsType<PickFirstAgent>(fixture.Agents[0]);
        var discard = Assert.Single(agent0.Requests.OfType<ChooseCardsRequest>());
        Assert.Equal(3, discard.MinCount);
    }

    [Fact]
    public async Task Keji_skips_discard_when_no_slash_was_used_in_play_phase()
    {
        var fixture = TestGames.NewGame(
            players: 5,
            deckSize: 100,
            identities: Identities,
            generalIds: ["lvmeng", "sunquan", "liubei", "guanyu", "diaochan"]);
        var engine = fixture.Engine;
        var state = engine.State;
        Assert.Contains("克己", state.Player(0).Skills);
        Assert.Equal(5, state.Player(0).Hp);

        await engine.PlayTurnAsync();

        Assert.Equal(6, state.Player(0).Hand.Count);
        Assert.Empty(state.DiscardPile);
        var agent0 = Assert.IsType<PickFirstAgent>(fixture.Agents[0]);
        Assert.Empty(agent0.Requests.OfType<ChooseCardsRequest>());
        Assert.Equal(1, state.CurrentPlayerId);
    }
}
