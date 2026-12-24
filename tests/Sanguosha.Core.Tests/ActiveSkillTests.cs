using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class ActiveSkillTests
{
    private static readonly Identity[] Identities =
    [
        Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Rebel, Identity.Renegade,
    ];

    private static List<string> TopFor(params string[] p0Hand)
    {
        var list = p0Hand.ToList();
        while (list.Count < 20)
        {
            list.Add("shan");
        }

        // cards 21..30 become the first draws during P0's turn (draw phase, 苦肉/制衡, etc.)
        list.AddRange(["sha", "sha", "tao", "shan", "tao", "shan", "tao", "shan", "tao", "shan"]);
        return list;
    }

    private static GameFixture NewScenario(
        IReadOnlyList<string> topCards,
        IReadOnlyList<string> generalIds,
        Func<int, IPlayerAgent>? agentFactory = null)
    {
        var deck = TestDecks.FromDefinitions(topCards.Concat(Enumerable.Repeat("shan", 60)).ToArray());
        return TestGames.NewGame(
            players: 5,
            deck: deck,
            identities: Identities,
            shuffleDeck: false,
            generalIds: generalIds,
            agentFactory: agentFactory);
    }

    [Fact]
    public async Task Zhiheng_discards_chosen_cards_and_draws_the_same_number_once_per_turn()
    {
        var playRequests = new List<PlayPhaseRequest>();
        var used = false;
        var fixture = NewScenario(
            TopFor("tao", "shan", "tao", "shan"),
            ["sunquan", "liubei", "caocao", "guanyu", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            playRequests.Add(play);
                            if (!used)
                            {
                                var skill = play.Options.Single(option => option.SkillId == "制衡");
                                used = true;
                                return PlayerDecision.Option(skill.Id);
                            }

                            return PlayerDecision.Option(
                                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseCardsRequest choose:
                            if (choose.Prompt.Contains("制衡"))
                            {
                                return PlayerDecision.Cards(1, 3);
                            }

                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("制衡", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(used);
        Assert.Contains(playRequests[0].Options, option =>
            option.Kind == PlayOptionKind.UseSkill && option.SkillId == "制衡");
        Assert.DoesNotContain(playRequests[^1].Options, option => option.SkillId == "制衡");
        Assert.Equal(5, state.Player(0).Hand.Count);
        Assert.Equal(new[] { 4, 21, 22, 23, 24 }, state.Player(0).Hand.ToArray());
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(3, state.DiscardPile);
        Assert.DoesNotContain(1, state.Player(0).Hand);
        Assert.DoesNotContain(3, state.Player(0).Hand);
        Assert.Contains("制衡", state.Player(0).UsedSkillsThisTurn);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Kurou_loses_hp_and_draws_two_cards_each_time()
    {
        var usedCount = 0;
        var fixture = NewScenario(
            TopFor("shan", "shan", "shan", "shan"),
            ["huanggai", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            if (usedCount < 2)
                            {
                                usedCount++;
                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.SkillId == "苦肉").Id);
                            }

                            return PlayerDecision.Option(
                                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("苦肉", state.Player(0).Skills);
        Assert.Equal(5, state.Player(0).Hp); // 黄盖 + 主公

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(2, usedCount);
        Assert.Equal(3, state.Player(0).Hp);
        Assert.Equal(3, state.Player(0).Hand.Count); // started 6, drew 4, discarded 7
        Assert.True(state.Player(0).Alive);
        Assert.Equal(1, state.CurrentPlayerId);
        Assert.NotEmpty(state.DrawPile);
    }

    [Fact]
    public async Task Qingnang_discards_one_hand_card_to_heal_a_wounded_player_once()
    {
        var used = false;
        var fixture = NewScenario(
            TopFor("shan", "shan", "shan", "shan"),
            ["huatuo", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            if (!used)
                            {
                                used = true;
                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.SkillId == "青囊").Id);
                            }

                            return PlayerDecision.Option(
                                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseOptionRequest option:
                            return PlayerDecision.Option(
                                option.Options.Single(candidate => candidate.Id == "target:1").Id);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(1).Hp = 2;
        Assert.Contains("青囊", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(4, state.Player(0).Hand.Count); // 6 - 1 discarded for 青囊 - 1 excess
        Assert.Contains("青囊", state.Player(0).UsedSkillsThisTurn);
        Assert.Equal(2, state.DiscardPile.Count(id => id is 1 or 2 or 3 or 4));
        Assert.Contains(1, state.DiscardPile);
        Assert.Contains(2, state.DiscardPile);
        Assert.DoesNotContain(state.DiscardPile, id => state.Player(0).Hand.Contains(id));
    }

    [Fact]
    public async Task Jieyin_heals_self_and_a_wounded_male_target_after_discarding_two_cards()
    {
        var used = false;
        var fixture = NewScenario(
            TopFor("shan", "shan", "shan", "shan"),
            ["sunshangxiang", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            if (!used)
                            {
                                used = true;
                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.SkillId == "结姻").Id);
                            }

                            return PlayerDecision.Option(
                                play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);
                        case ChooseOptionRequest option:
                            return PlayerDecision.Option(
                                option.Options.Single(candidate => candidate.Id == "target:1").Id);
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        state.Player(0).Hp = 2;
        state.Player(1).Hp = 2;
        Assert.Contains("结姻", state.Player(0).Skills);
        Assert.Equal(4, state.Player(0).MaxHp); // 孙尚香 + 主公

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(0).Hp);
        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(3, state.Player(0).Hand.Count); // 6 - 2 for 结姻 - 1 excess (HP is 3 now)
        Assert.Contains("结姻", state.Player(0).UsedSkillsThisTurn);
        Assert.Empty(state.ProcessingArea);
    }

    [Fact]
    public async Task Zhouyu_yingzi_logs_skill_trigger_and_fanjian_executes()
    {
        var usedFanjian = false;
        var fixture = NewScenario(
            TopFor("shan", "shan", "shan", "shan"),
            ["zhouyu", "sunquan", "liubei", "caocao", "diaochan"],
            i => i == 0
                ? new RespondAgent(request => request switch
                {
                    PlayPhaseRequest play when !usedFanjian =>
                        UseFanjian(play, () => usedFanjian = true),
                    PlayPhaseRequest play =>
                        PlayerDecision.Option(play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id),
                    ChooseOptionRequest option =>
                        PlayerDecision.Option(option.Options.First(candidate => candidate.Id == "target:1").Id),
                    ChooseCardsRequest choose =>
                        PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray()),
                    _ => throw new InvalidOperationException($"Unexpected {request.GetType().Name}"),
                })
                : new PickFirstAgent());

        await fixture.Engine.PlayTurnAsync();

        var state = fixture.Engine.State;
        Assert.True(usedFanjian);
        Assert.Contains(state.Log, line => line.Contains("[英姿]", StringComparison.Ordinal));
        Assert.Contains(state.Log, line => line.Contains("[反间]", StringComparison.Ordinal));
        Assert.Contains("反间", state.Player(0).UsedSkillsThisTurn);

        static PlayerDecision UseFanjian(PlayPhaseRequest play, Action markUsed)
        {
            markUsed();
            var option = play.Options.Single(item => item.Kind == PlayOptionKind.UseSkill && item.SkillId == "反间");
            return PlayerDecision.Option(option.Id);
        }
    }
}
