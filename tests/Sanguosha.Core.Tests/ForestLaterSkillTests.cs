using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Tests;

public class ForestLaterSkillTests
{
    private static readonly Identity[] Identities =
    [
        Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Rebel, Identity.Renegade,
    ];

    private static List<string> TopFor(
        IReadOnlyList<string> p0Hand,
        IReadOnlyList<string> p1Hand,
        int extraDrawCards = 2)
    {
        var list = p0Hand.Concat(p1Hand).ToList();
        while (list.Count < 20)
        {
            list.Add("shan");
        }

        for (var i = 0; i < extraDrawCards; i++)
        {
            list.Add("tao");
        }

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

    private static PlayerDecision EndPhase(PlayPhaseRequest play) =>
        PlayerDecision.Option(play.Options.Single(option => option.Kind == PlayOptionKind.EndPhase).Id);

    [Fact]
    public async Task Songwei_lets_another_wei_character_judge_black_and_let_lord_caopi_draw()
    {
        var top = TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]);
        top.Add("lebu"); // id 23, moved into P1's judgment area
        var fixture = NewScenario(
            top,
            ["caopi", "caocao", "sunquan", "liubei", "diaochan"],
            i =>
            {
                if (i != 1)
                {
                    return new PickFirstAgent();
                }

                return new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("颂威"):
                            return PlayerDecision.Option("yes");
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                });
            });
        var state = fixture.Engine.State;
        state.DrawPile.Remove(23);
        state.Player(1).JudgmentArea.Add(23);
        state.CurrentPlayerId = 1;
        Assert.Contains("颂威", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(5, state.Player(0).Hand.Count); // 曹操's black judgment let 曹丕 draw one card
        Assert.Equal(4, state.Player(1).Hp);
        Assert.Contains(state.Log, line => line.Contains("颂威"));
    }

    [Fact]
    public async Task Luanwu_makes_every_other_character_lose_one_hp_when_they_choose_that_option()
    {
        var used = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["jiaxu", "sunquan", "liubei", "caocao", "diaochan"],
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
                                    play.Options.Single(option => option.SkillId == "乱武").Id);
                            }

                            return EndPhase(play);
                        case ChooseOptionRequest option when option.Prompt.Contains("乱武："):
                            return PlayerDecision.Option("losehp");
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("乱武", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(3, state.Player(2).Hp);
        Assert.Equal(3, state.Player(3).Hp);
        Assert.Equal(2, state.Player(4).Hp);
        Assert.Equal(4, state.Player(0).Hp);
        Assert.Contains("乱武已用", state.Player(0).Flags);
    }

    [Fact]
    public async Task Guixin_takes_one_card_from_each_other_character_then_flips()
    {
        var picks = 0;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["shencaocao", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("归心"):
                            return PlayerDecision.Option("yes");
                        case ChooseTargetCardRequest target:
                            picks++;
                            return PlayerDecision.Option(target.Options[0].Id);
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("归心", state.Player(0).Skills);

        await fixture.Engine.DealDamageAsync(2, 0, 1);

        Assert.Equal(4, picks);
        Assert.Equal(3, state.Player(0).Hp);
        Assert.Equal(8, state.Player(0).Hand.Count); // 4 initial + one from each of 4 others
        Assert.Equal(3, state.Player(1).Hand.Count);
        Assert.Equal(3, state.Player(2).Hand.Count);
        Assert.Equal(3, state.Player(3).Hand.Count);
        Assert.Equal(3, state.Player(4).Hand.Count);
        Assert.Contains("翻面", state.Player(0).Flags);
    }

    [Fact]
    public async Task Guixin_removes_cards_from_all_zones_and_second_use_flips_back_face_up()
    {
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["bagua", "lebu", "shan", "shan"]),
            ["shencaocao", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case ChooseOptionRequest option when option.Prompt.Contains("归心"):
                            return PlayerDecision.Option("yes");
                        case ChooseTargetCardRequest target:
                            // 优先选装备或判定牌以验证多区域失牌，否则选手牌
                            var preferred = target.Options.FirstOrDefault(o => o.Zone != TargetCardZone.Hand)
                                            ?? target.Options[0];
                            return PlayerDecision.Option(preferred.Id);
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;

        // 给 1 号位装装备、2 号位挂判定牌
        var equipId = state.Player(1).Hand[0];
        state.Player(1).Hand.Remove(equipId);
        state.Player(1).Equipment[Sanguosha.Core.Cards.EquipSlot.Armor] = equipId;

        var judgeId = state.Player(1).Hand[0];
        state.Player(1).Hand.Remove(judgeId);
        state.Player(2).JudgmentArea.Add(judgeId);

        // 受到 2 点伤害：两次归心应各从其余 4 人处拿 1 张牌，且翻面两次回到正面
        await fixture.Engine.DealDamageAsync(3, 0, 2);

        Assert.Equal(2, state.Player(0).Hp);
        Assert.Equal(12, state.Player(0).Hand.Count); // 4 + 4 + 4
        Assert.Empty(state.Player(1).Equipment);
        Assert.Single(state.Player(1).Hand); // 原剩 2 手牌，第 1 次拿装备、第 2 次拿 1 手牌
        Assert.Empty(state.Player(2).JudgmentArea);
        Assert.Equal(3, state.Player(2).Hand.Count); // 原 4 手牌，第 1 次拿判定牌、第 2 次拿 1 手牌
        Assert.Equal(2, state.Player(3).Hand.Count); // 4 - 2
        Assert.Equal(2, state.Player(4).Hand.Count); // 4 - 2
        Assert.DoesNotContain("翻面", state.Player(0).Flags);

        var view = Sanguosha.Core.Net.GameViewBuilder.Create(state, 0);
        Assert.False(view.Players.Single(p => p.Id == 0).IsFaceDown);
        Assert.Equal(2, view.Players.Single(p => p.Id == 3).HandCount);
    }

    [Fact]
    public async Task Wumou_makes_shenlvbu_spend_a_rage_mark_when_using_a_trick()
    {
        var wumouPromptSeen = false;
        var fixture = NewScenario(
            TopFor(["wuzhong", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["shenlvbu", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                        {
                            var option = play.Options.FirstOrDefault(candidate =>
                                candidate.Kind == PlayOptionKind.UseCard && candidate.CardId == 1);
                            return option is not null ? PlayerDecision.Option(option.Id) : EndPhase(play);
                        }
                        case ChooseOptionRequest option when option.Prompt.Contains("无谋"):
                            wumouPromptSeen = true;
                            return PlayerDecision.Option("mark");
                        case ChooseCardsRequest choose:
                            return PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray());
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Equal(2, state.Player(0).RageMarks);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(wumouPromptSeen);
        Assert.Equal(1, state.Player(0).RageMarks); // 2 - 1
        Assert.Equal(6, state.Player(0).Hand.Count); // 4 + 2 draw - 1 used + 2 wuzhong - 1 discard
        Assert.Contains(1, state.DiscardPile);
    }

    [Fact]
    public async Task Wuqian_grants_wushuang_so_a_target_with_one_jink_still_takes_damage()
    {
        var usedWuqian = false;
        var usedSha = false;
        var fixture = NewScenario(
            TopFor(["sha", "shan", "shan", "shan"], ["shan", "tao", "tao", "tao"]),
            ["shenlvbu", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            if (!usedWuqian)
                            {
                                usedWuqian = true;
                                return PlayerDecision.Option(
                                    play.Options.Single(option => option.SkillId == "无前").Id);
                            }

                            if (!usedSha)
                            {
                                var option = play.Options.FirstOrDefault(candidate =>
                                    candidate.Kind == PlayOptionKind.UseCard &&
                                    candidate.CardId == 1 &&
                                    candidate.TargetIds.SequenceEqual(new[] { 1 }));
                                if (option is not null)
                                {
                                    usedSha = true;
                                    return PlayerDecision.Option(option.Id);
                                }
                            }

                            return EndPhase(play);
                        case ChooseOptionRequest option when option.Prompt.Contains("无前"):
                            return PlayerDecision.Option("target:1");
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Equal(2, state.Player(0).RageMarks);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(usedSha);
        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(4, state.Player(1).Hand.Count); // single 闪 could not be played because 无双 at 1; it stays
        Assert.Equal(1, state.Player(0).RageMarks); // -2 for 无前, +1 for damage dealt via 狂暴
        Assert.Contains("无前", state.Player(0).UsedSkillsThisTurn);
    }

    [Fact]
    public async Task Shenfen_spends_six_marks_hits_everyone_flips_and_discards_cards()
    {
        var used = false;
        var fixture = NewScenario(
            TopFor(["shan", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["shenlvbu", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request => request is PlayPhaseRequest play
                    ? (used
                        ? EndPhase(play)
                        : UseShenfen(play, ref used))
                    : throw new InvalidOperationException($"Unexpected {request.GetType().Name}")));
        var state = fixture.Engine.State;
        state.Player(0).RageMarks = 6;
        Assert.Contains("神愤", state.Player(0).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.True(used);
        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(3, state.Player(2).Hp);
        Assert.Equal(3, state.Player(3).Hp);
        Assert.Equal(2, state.Player(4).Hp);
        Assert.Equal(4, state.Player(0).RageMarks); // 6 - 6 + 4 marks from 狂暴 for 4 damage
        Assert.Contains("翻面", state.Player(0).Flags);
        Assert.Equal(6, state.Player(0).Hand.Count); // Shen Lvbu keeps his own 6 cards (5+1 Lord HP)
        Assert.Empty(state.Player(1).Hand); // Other players discard 4 hand cards!
        Assert.Empty(state.Player(2).Hand);
        Assert.Empty(state.Player(3).Hand);
        Assert.Empty(state.Player(4).Hand);
        Assert.Contains("神愤", state.Player(0).UsedSkillsThisTurn);
    }

    [Fact]
    public async Task Muwu_prevents_black_trick_targeting_jiaxu()
    {
        int[]? recordedTargets = null;
        var used = false;
        var fixture = NewScenario(
            TopFor(["guohe", "shan", "shan", "shan"], ["shan", "shan", "shan", "shan"]),
            ["sunquan", "jiaxu", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new PickFirstAgent()
                : new RespondAgent(request =>
                {
                    switch (request)
                    {
                        case PlayPhaseRequest play:
                            if (!used)
                            {
                                var options = play.Options.Where(candidate =>
                                    candidate.Kind == PlayOptionKind.UseCard && candidate.CardId == 1).ToArray();
                                recordedTargets = options.SelectMany(candidate => candidate.TargetIds).Distinct().ToArray();
                                var option = options.FirstOrDefault(candidate =>
                                    candidate.TargetIds.SequenceEqual(new[] { 2 }));
                                if (option is not null)
                                {
                                    used = true;
                                    return PlayerDecision.Option(option.Id);
                                }
                            }

                            return EndPhase(play);
                        case ChooseTargetCardRequest target:
                            return PlayerDecision.Option(target.Options[0].Id);
                        default:
                            throw new InvalidOperationException($"Unexpected {request.GetType().Name}");
                    }
                }));
        var state = fixture.Engine.State;
        Assert.Contains("帷幕", state.Player(1).Skills);

        await fixture.Engine.PlayTurnAsync();

        Assert.NotNull(recordedTargets);
        Assert.DoesNotContain(1, recordedTargets!); // 贾诩 cannot be the target
        Assert.Equal(new[] { 2, 3, 4 }, recordedTargets!.OrderBy(id => id).ToArray());
        Assert.Equal(3, state.Player(2).Hand.Count);
    }

    private static PlayerDecision UseShenfen(PlayPhaseRequest play, ref bool used)
    {
        used = true;
        return PlayerDecision.Option(play.Options.Single(option => option.SkillId == "神愤").Id);
    }
}
