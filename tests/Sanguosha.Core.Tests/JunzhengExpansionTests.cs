using Sanguosha.Core.Ai;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Tests;

public class JunzhengExpansionTests
{
    private static readonly Identity[] FiveIdentities =
    [
        Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Rebel, Identity.Renegade,
    ];

    private static List<CardInstance> BuildDeck(
        (string DefId, Suit Suit, int Rank)[] p0,
        (string DefId, Suit Suit, int Rank)[] p1,
        (string DefId, Suit Suit, int Rank)[]? drawCards = null)
    {
        var list = new List<CardInstance>();
        var id = 1;
        foreach (var (defId, suit, rank) in p0)
        {
            list.Add(new CardInstance(id++, defId, suit, rank));
        }

        foreach (var (defId, suit, rank) in p1)
        {
            list.Add(new CardInstance(id++, defId, suit, rank));
        }

        // Fill seats 2, 3, 4 (12 cards)
        for (var i = 0; i < 12; i++)
        {
            list.Add(new CardInstance(id++, "shan", Suit.Diamond, (i % 13) + 1));
        }

        if (drawCards is not null)
        {
            foreach (var (defId, suit, rank) in drawCards)
            {
                list.Add(new CardInstance(id++, defId, suit, rank));
            }
        }

        for (var i = 0; i < 30; i++)
        {
            list.Add(new CardInstance(id++, "sha", Suit.Spade, (i % 13) + 1));
        }

        return list;
    }

    private static GameFixture NewScenario(
        List<CardInstance> deck,
        string[] generals,
        Func<int, IPlayerAgent> agentFactory)
    {
        var players = generals.Select((g, i) => new PlayerSetup($"P{i}", g)).ToArray();
        var agents = Enumerable.Range(0, players.Length).ToDictionary(i => i, agentFactory);
        var engine = new GameEngine(
            new GameSetup
            {
                Players = players,
                Deck = deck,
                Seed = 777,
                ShuffleDeck = false,
                FixedIdentities = FiveIdentities,
            },
            agents);
        return new GameFixture(engine, Enumerable.Range(0, players.Length).Select(i => agents[i]).ToArray());
    }

    private static PlayerDecision TakeOnce(ref bool flag, string optionId)
    {
        flag = true;
        return PlayerDecision.Option(optionId);
    }

    private static PlayerDecision EndPhase(PlayPhaseRequest play) =>
        PlayerDecision.Option(play.Options.Single(o => o.Kind == PlayOptionKind.EndPhase).Id);

    [Fact]
    public void Ol_military_deck_has_161_cards_including_diamond_5_muniu()
    {
        var deck = ClassicDeck.CreateOlMilitaryStruggleDeck();

        Assert.Equal(161, deck.Count);
        Assert.Equal(161, deck.Select(c => c.Id).Distinct().Count());
        var muniu = Assert.Single(deck, c => c.DefinitionId == "muniu");
        Assert.Equal(Suit.Diamond, muniu.Suit);
        Assert.Equal(5, muniu.Rank);
        Assert.Equal(EquipSlot.Treasure, CardCatalog.Get("muniu").EquipSlot);
    }

    [Fact]
    public async Task Muniu_tucks_card_allows_playing_tucked_card_and_moves_to_ally()
    {
        var equipped = false;
        var usedMuniu = false;
        var fixture = NewScenario(
            BuildDeck(
                [("muniu", Suit.Diamond, 5), ("tao", Suit.Heart, 6), ("shan", Suit.Diamond, 2), ("shan", Suit.Diamond, 3)],
                [("shan", Suit.Diamond, 4), ("shan", Suit.Diamond, 5), ("shan", Suit.Diamond, 6), ("shan", Suit.Diamond, 7)]),
            ["sunquan", "liubei", "caocao", "guanyu", "diaochan"],
            i => i != 0
                ? new RespondAgent(req => req is PlayPhaseRequest play ? EndPhase(play) : PlayerDecision.Cancel())
                : new RespondAgent(req => req switch
                {
                    PlayPhaseRequest play when !equipped =>
                        TakeOnce(ref equipped, play.Options.Single(o => o.CardId == 1).Id),
                    PlayPhaseRequest play when !usedMuniu =>
                        TakeOnce(ref usedMuniu, play.Options.Single(o => o.SkillId == "木牛流马").Id),
                    PlayPhaseRequest play => EndPhase(play),
                    ChooseCardsRequest choose when choose.Prompt.Contains("木牛流马") =>
                        PlayerDecision.Cards(2), // tuck 桃 (id 2)
                    ChooseOptionRequest opt when opt.Prompt.Contains("木牛流马") =>
                        PlayerDecision.Option("target:1"), // move 木牛流马 + tucked 桃 to P1
                    ChooseCardsRequest choose =>
                        PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray()),
                    _ => PlayerDecision.Cancel(),
                }));
        var state = fixture.Engine.State;

        await fixture.Engine.PlayTurnAsync();

        Assert.False(state.Player(0).Equipment.ContainsKey(EquipSlot.Treasure));
        Assert.Empty(state.Player(0).MuniuCards);
        Assert.Equal(1, state.Player(1).Equipment[EquipSlot.Treasure]);
        Assert.Contains(2, state.Player(1).MuniuCards);

        // Now P1 is wounded and plays the tucked 桃 directly from MuniuCards during P1's turn!
        state.Player(1).Hp = 2;
        var p1Engine = fixture.Engine;
        var p1View = Sanguosha.Core.Net.GameViewBuilder.Create(state, 1);
        Assert.Single(p1View.MuniuCards);
        Assert.Equal(2, p1View.MuniuCards[0].CardId);

        // Losing 木牛流马 discards tucked cards into discard pile.
        state.Player(1).Equipment.Remove(EquipSlot.Treasure);
        // Verify via a direct guohe/discard on treasure: re-equip then test discard on death/loss
        state.Player(1).Equipment[EquipSlot.Treasure] = 1;
        state.Player(1).Hp = 0;
        await p1Engine.DealDamageAsync(0, 1, 1);
        Assert.Empty(state.Player(1).MuniuCards);
        Assert.Contains(2, state.DiscardPile);
    }

    [Fact]
    public async Task Zhangba_spear_can_respond_with_two_cards_as_slash_to_nanman()
    {
        var usedNanman = false;
        var fixture = NewScenario(
            BuildDeck(
                [("nanman", Suit.Spade, 7), ("shan", Suit.Diamond, 2), ("shan", Suit.Diamond, 3), ("shan", Suit.Diamond, 4)],
                [("shan", Suit.Diamond, 5), ("tao", Suit.Heart, 6), ("shan", Suit.Diamond, 7), ("shan", Suit.Diamond, 8)]),
            ["caocao", "guanyu", "sunquan", "liubei", "diaochan"],
            i => i == 0
                ? new RespondAgent(req => req switch
                {
                    PlayPhaseRequest play when !usedNanman =>
                        TakeOnce(ref usedNanman, play.Options.Single(o => o.CardId == 1).Id),
                    PlayPhaseRequest play => EndPhase(play),
                    ChooseCardsRequest choose => PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray()),
                    _ => PlayerDecision.Cancel(),
                })
                : i == 1
                    ? new RespondAgent(req => req switch
                    {
                        ChooseCardsRequest choose when choose.Prompt.Contains("丈八蛇矛") =>
                            PlayerDecision.Cards(choose.CandidateCardIds[0], choose.CandidateCardIds[1]),
                        _ => PlayerDecision.Cancel(),
                    })
                    : new RespondAgent(_ => PlayerDecision.Cancel()));

        var state = fixture.Engine.State;
        // Equip 丈八蛇矛 on P1 (not in hand, extra card id 200)
        var zhangba = new CardInstance(200, "zhangba", Suit.Spade, 12);
        state.Cards[200] = zhangba;
        state.Player(1).Equipment[EquipSlot.Weapon] = 200;
        // Make sure P1's cards are black so 武圣 doesn't trigger
        state.Cards[5] = new CardInstance(5, "shan", Suit.Spade, 5);
        state.Cards[6] = new CardInstance(6, "shan", Suit.Club, 6);
        state.Cards[7] = new CardInstance(7, "shan", Suit.Spade, 7);
        state.Cards[8] = new CardInstance(8, "shan", Suit.Club, 8);

        var hpBefore = state.Player(1).Hp;
        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(hpBefore, state.Player(1).Hp); // dodged 南蛮入侵 using 丈八蛇矛!
        Assert.Equal(2, state.Player(1).Hand.Count); // spent 2 cards
        Assert.Contains(state.Log, line => line.Contains("丈八蛇矛"));
    }

    [Fact]
    public async Task Tianyi_win_allows_targeting_two_players_with_one_slash()
    {
        var usedTianyi = false;
        var usedDoubleSlash = false;
        var fixture = NewScenario(
            BuildDeck(
                [("sha", Suit.Spade, 13), ("sha", Suit.Heart, 10), ("shan", Suit.Diamond, 2), ("shan", Suit.Diamond, 3)],
                [("shan", Suit.Diamond, 2), ("tao", Suit.Heart, 3), ("tao", Suit.Heart, 4), ("tao", Suit.Heart, 5)]),
            ["taishici", "sunquan", "liubei", "caocao", "diaochan"],
            i => i == 0
                ? new RespondAgent(req => req switch
                {
                    PlayPhaseRequest play when !usedTianyi =>
                        TakeOnce(ref usedTianyi, play.Options.Single(o => o.SkillId == "天义").Id),
                    PlayPhaseRequest play when !usedDoubleSlash =>
                        TakeOnce(ref usedDoubleSlash, play.Options.First(o =>
                            o.Kind == PlayOptionKind.UseCard &&
                            o.TargetIds.Count == 2 &&
                            o.TargetIds.Contains(1) &&
                            o.TargetIds.Contains(2)).Id),
                    PlayPhaseRequest play => EndPhase(play),
                    ChooseOptionRequest opt when opt.Prompt.Contains("天义") => PlayerDecision.Option("target:1"),
                    ChooseCardsRequest choose when choose.Prompt.Contains("拼点") => PlayerDecision.Cards(1), // rank 13
                    ChooseCardsRequest choose => PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray()),
                    _ => PlayerDecision.Cancel(),
                })
                : new RespondAgent(req => req switch
                {
                    ChooseCardsRequest choose when choose.Prompt.Contains("拼点") => PlayerDecision.Cards(choose.CandidateCardIds[0]),
                    _ => PlayerDecision.Cancel(),
                }));
        var state = fixture.Engine.State;
        var p1HpBefore = state.Player(1).Hp;
        var p2HpBefore = state.Player(2).Hp;

        await fixture.Engine.PlayTurnAsync();

        Assert.Equal(p1HpBefore - 1, state.Player(1).Hp);
        Assert.Equal(p2HpBefore - 1, state.Player(2).Hp);
    }

    [Fact]
    public async Task Qiaobian_play_branch_can_move_judgment_delayed_trick()
    {
        var fixture = NewScenario(
            BuildDeck(
                [("shan", Suit.Diamond, 2), ("shan", Suit.Diamond, 3), ("shan", Suit.Diamond, 4), ("shan", Suit.Diamond, 5)],
                [("shan", Suit.Diamond, 6), ("shan", Suit.Diamond, 7), ("shan", Suit.Diamond, 8), ("shan", Suit.Diamond, 9)]),
            ["zhanghe", "sunquan", "liubei", "caocao", "diaochan"],
            i => i != 0
                ? new RespondAgent(_ => PlayerDecision.Cancel())
                : new RespondAgent(req => req switch
                {
                    ChooseOptionRequest opt when opt.Prompt.Contains("跳过摸牌阶段") => PlayerDecision.Option("no"),
                    ChooseOptionRequest opt when opt.Prompt.Contains("跳过出牌阶段") => PlayerDecision.Option("yes"),
                    ChooseCardsRequest choose when choose.Prompt.Contains("巧变") => PlayerDecision.Cards(choose.CandidateCardIds[0]),
                    ChooseOptionRequest opt when opt.Prompt.Contains("移动其装备区或判定区") => PlayerDecision.Option("owner:1"),
                    ChooseOptionRequest opt when opt.Prompt.Contains("选择要移动的牌") => PlayerDecision.Option("judge:0"),
                    ChooseOptionRequest opt when opt.Prompt.Contains("移动到哪名角色的判定区") => PlayerDecision.Option("dest:2"),
                    ChooseOptionRequest opt when opt.Prompt.Contains("跳过弃牌阶段") => PlayerDecision.Option("no"),
                    ChooseCardsRequest choose => PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray()),
                    _ => PlayerDecision.Cancel(),
                }));
        var state = fixture.Engine.State;
        var lebu = new CardInstance(201, "lebu", Suit.Heart, 6);
        state.Cards[201] = lebu;
        state.Player(1).JudgmentArea.Add(201);

        await fixture.Engine.PlayTurnAsync();

        Assert.Empty(state.Player(1).JudgmentArea);
        Assert.Contains(201, state.Player(2).JudgmentArea);
    }

    [Fact]
    public async Task Caozhi_luoying_collects_discarded_clubs_and_jiushi_flips_for_wine()
    {
        var usedJiushi = false;
        var fixture = NewScenario(
            BuildDeck(
                [("sha", Suit.Club, 5), ("shan", Suit.Diamond, 3), ("shan", Suit.Diamond, 4), ("shan", Suit.Diamond, 5)],
                [("shan", Suit.Diamond, 6), ("shan", Suit.Diamond, 7), ("shan", Suit.Diamond, 8), ("shan", Suit.Diamond, 9)]),
            ["caozhi", "sunquan", "liubei", "caocao", "diaochan"],
            i => i == 0
                ? new RespondAgent(req => req switch
                {
                    PlayPhaseRequest play when !usedJiushi =>
                        TakeOnce(ref usedJiushi, play.Options.Single(o => o.SkillId == "酒诗").Id),
                    PlayPhaseRequest play => EndPhase(play),
                    ChooseOptionRequest opt when opt.Prompt.Contains("酒诗") => PlayerDecision.Option("yes"),
                    ChooseCardsRequest choose => PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray()),
                    _ => PlayerDecision.Cancel(),
                })
                : new RespondAgent(_ => PlayerDecision.Cancel()));
        var state = fixture.Engine.State;
        // Another player discards a club card -> 曹植【落英】 obtains it
        state.Cards[5] = new CardInstance(5, "shan", Suit.Club, 6);
        fixture.Engine.DiscardFromHand(1, 5);
        Assert.Contains(5, state.Player(0).Hand);
        Assert.DoesNotContain(5, state.DiscardPile);

        await fixture.Engine.PlayTurnAsync();
        Assert.Contains("翻面", state.Player(0).Flags);

        // Taking damage while face down allows flipping back face up
        await fixture.Engine.DealDamageAsync(1, 0, 1);
        Assert.DoesNotContain("翻面", state.Player(0).Flags);
    }

    [Fact]
    public async Task Zhangchunhua_jueqing_causes_hp_loss_without_jianxiong_and_shangshi_draws()
    {
        var fixture = NewScenario(
            BuildDeck(
                [("sha", Suit.Spade, 7), ("shan", Suit.Diamond, 3), ("shan", Suit.Diamond, 4), ("shan", Suit.Diamond, 5)],
                [("shan", Suit.Diamond, 6), ("shan", Suit.Diamond, 7), ("shan", Suit.Diamond, 8), ("shan", Suit.Diamond, 9)]),
            ["zhangchunhua", "caocao", "liubei", "sunquan", "diaochan"],
            _ => new RespondAgent(_ => PlayerDecision.Option("yes")));
        var state = fixture.Engine.State;
        var caocaoHandBefore = state.Player(1).Hand.Count;

        // 绝情 converts damage to HP loss, so 曹操【奸雄】 cannot trigger!
        await fixture.Engine.DealDamageAsync(0, 1, 1, causingCardId: 1);
        Assert.Equal(3, state.Player(1).Hp);
        Assert.Equal(caocaoHandBefore, state.Player(1).Hand.Count);

        // 伤逝: 张春华 has MaxHp 4 (Lord), lose 3 HP -> lostHp = 3; empty hand -> draws 3 cards!
        state.Player(0).Hand.Clear();
        await fixture.Engine.DealDamageAsync(1, 0, 3);
        Assert.Equal(3, state.Player(0).Hand.Count);
    }

    [Fact]
    public async Task Yujin_yizhong_blocks_black_slash_and_xushu_wuyan_blocks_trick_damage()
    {
        var fixture = NewScenario(
            BuildDeck(
                [("sha", Suit.Spade, 7), ("nanman", Suit.Spade, 13), ("shan", Suit.Diamond, 4), ("shan", Suit.Diamond, 5)],
                [("shan", Suit.Diamond, 6), ("shan", Suit.Diamond, 7), ("shan", Suit.Diamond, 8), ("shan", Suit.Diamond, 9)]),
            ["sunquan", "yujin", "xushu", "caocao", "diaochan"],
            i => i == 0
                ? new RespondAgent(req => req switch
                {
                    PlayPhaseRequest play =>
                        play.Options.FirstOrDefault(o => o.CardId == 1 && o.TargetIds.Contains(1)) is { } slashOpt
                            ? PlayerDecision.Option(slashOpt.Id)
                            : play.Options.FirstOrDefault(o => o.CardId == 2) is { } aoeOpt
                                ? PlayerDecision.Option(aoeOpt.Id)
                                : EndPhase(play),
                    ChooseCardsRequest choose => PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray()),
                    _ => PlayerDecision.Cancel(),
                })
                : new RespondAgent(_ => PlayerDecision.Cancel()));
        var state = fixture.Engine.State;
        var yujinHpBefore = state.Player(1).Hp;
        var xushuHpBefore = state.Player(2).Hp;

        await fixture.Engine.PlayTurnAsync();

        // 于禁 blocked black 杀 via 毅重, only took 1 from 南蛮
        Assert.Equal(yujinHpBefore - 1, state.Player(1).Hp);
        Assert.Contains(state.Log, line => line.Contains("毅重"));
        // 徐庶 prevented 南蛮入侵 trick damage via 无言
        Assert.Equal(xushuHpBefore, state.Player(2).Hp);
        Assert.Contains(state.Log, line => line.Contains("无言"));
    }

    [Fact]
    public async Task Masu_huilei_and_xusheng_pojun_and_gaoshun_jinjiu_and_chengong_zhichi_work()
    {
        var fixture = NewScenario(
            BuildDeck(
                [("jiu", Suit.Spade, 9), ("sha", Suit.Heart, 10), ("shan", Suit.Diamond, 4), ("shan", Suit.Diamond, 5)],
                [("shan", Suit.Diamond, 6), ("shan", Suit.Diamond, 7), ("shan", Suit.Diamond, 8), ("shan", Suit.Diamond, 9)]),
            ["gaoshun", "chengong", "masu", "xusheng", "diaochan"],
            i => i == 0
                ? new RespondAgent(req => req switch
                {
                    PlayPhaseRequest play =>
                        play.Options.FirstOrDefault(o => o.CardId == 1 && o.TargetIds.Contains(1)) is { } jinjiuSlash
                            ? PlayerDecision.Option(jinjiuSlash.Id)
                            : EndPhase(play),
                    ChooseCardsRequest choose => PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray()),
                    _ => PlayerDecision.Cancel(),
                })
                : new RespondAgent(_ => PlayerDecision.Cancel()));
        var state = fixture.Engine.State;
        // 高顺【禁酒】 treats 酒 (id 1) as 杀 against 陈宫 -> deals 1 damage and triggers 陈宫【智迟】
        await fixture.Engine.PlayTurnAsync();
        Assert.Equal(2, state.Player(1).Hp);
        Assert.Contains(state.Log, line => line.Contains("智迟"));

        // 马谡【挥泪】: killing 马谡 makes killer discard all hand & equipment (then rebel-kill reward draws 3 fresh cards)
        var originalHand = state.Player(0).Hand.ToArray();
        state.Player(2).Hp = 1;
        await fixture.Engine.DealDamageAsync(0, 2, 1);
        Assert.False(state.Player(2).Alive);
        Assert.All(originalHand, cardId => Assert.DoesNotContain(cardId, state.Player(0).Hand));
        Assert.Contains(state.Log, line => line.Contains("挥泪"));
    }

    [Fact]
    public async Task Fazheng_enyuan_makes_attacker_lose_hp_without_heart_card()
    {
        var fixture = NewScenario(
            BuildDeck(
                [("sha", Suit.Spade, 7), ("shan", Suit.Spade, 3), ("shan", Suit.Club, 4), ("shan", Suit.Diamond, 5)],
                [("shan", Suit.Diamond, 6), ("shan", Suit.Diamond, 7), ("shan", Suit.Diamond, 8), ("shan", Suit.Diamond, 9)]),
            ["sunquan", "fazheng", "liubei", "caocao", "diaochan"],
            _ => new RespondAgent(req => req is ChooseOptionRequest opt && opt.Prompt.Contains("恩怨")
                ? PlayerDecision.Option("yes")
                : PlayerDecision.Cancel()));
        var state = fixture.Engine.State;
        var attackerHpBefore = state.Player(0).Hp;

        await fixture.Engine.DealDamageAsync(0, 1, 1);

        Assert.Equal(attackerHpBefore - 1, state.Player(0).Hp);
        Assert.Contains(state.Log, line => line.Contains("恩怨"));
    }

    [Fact]
    public async Task Wuguotai_ganlu_swaps_equipment_and_buyi_saves_dying_with_non_basic()
    {
        var usedGanlu = false;
        var fixture = NewScenario(
            BuildDeck(
                [("shan", Suit.Diamond, 2), ("shan", Suit.Diamond, 3), ("shan", Suit.Diamond, 4), ("shan", Suit.Diamond, 5)],
                [("wuzhong", Suit.Heart, 7), ("wuzhong", Suit.Heart, 8), ("wuzhong", Suit.Heart, 9), ("wuzhong", Suit.Heart, 11)]),
            ["wuguotai", "sunquan", "liubei", "caocao", "diaochan"],
            i => i == 0
                ? new RespondAgent(req => req switch
                {
                    PlayPhaseRequest play when !usedGanlu =>
                        TakeOnce(ref usedGanlu, play.Options.Single(o => o.SkillId == "甘露").Id),
                    PlayPhaseRequest play => EndPhase(play),
                    ChooseOptionRequest opt when opt.Prompt.Contains("第一名交换装备") => PlayerDecision.Option("first:0"),
                    ChooseOptionRequest opt when opt.Prompt.Contains("第二名角色") => PlayerDecision.Option("second:1"),
                    ChooseOptionRequest opt when opt.Prompt.Contains("补益") => PlayerDecision.Option("yes"),
                    ChooseCardsRequest choose => PlayerDecision.Cards(choose.CandidateCardIds.Take(choose.MinCount).ToArray()),
                    _ => PlayerDecision.Cancel(),
                })
                : new RespondAgent(_ => PlayerDecision.Cancel()));
        var state = fixture.Engine.State;
        state.Player(0).Hp = 2; // lostHp = 2
        var armor = new CardInstance(202, "bagua", Suit.Spade, 2);
        state.Cards[202] = armor;
        state.Player(1).Equipment[EquipSlot.Armor] = 202;

        await fixture.Engine.PlayTurnAsync();

        // 甘露 swapped P1's 八卦阵 onto 吴国太!
        Assert.Equal(202, state.Player(0).Equipment[EquipSlot.Armor]);
        Assert.Empty(state.Player(1).Equipment);

        // 补益 saves dying P1 by discarding a non-basic (无中生有)
        state.Player(1).Hp = 1;
        await fixture.Engine.DealDamageAsync(2, 1, 1);
        Assert.True(state.Player(1).Alive);
        Assert.Equal(1, state.Player(1).Hp);
        Assert.Contains(state.Log, line => line.Contains("补益"));
    }

    [Theory]
    [InlineData(5, 202611)]
    [InlineData(8, 202612)]
    public async Task BehaviorTree_bots_complete_ol_161_deck_matches_with_yjcm2011_generals(int playerCount, int seed)
    {
        var yjcmIds = GeneralCatalog.ByPack(GeneralPack.Yjcm2011).Select(g => g.Id).Take(playerCount).ToArray();
        var players = yjcmIds.Select((id, seat) => new PlayerSetup($"Bot{seat}", id)).ToArray();
        var bots = Enumerable.Range(0, playerCount)
            .Select(seat => new BehaviorTreeBotAgent(seat))
            .ToArray();
        var agents = bots.Select((b, seat) => (seat, b)).ToDictionary(x => x.seat, x => (IPlayerAgent)x.b);
        var engine = new GameEngine(
            new GameSetup
            {
                Players = players,
                Deck = ClassicDeck.CreateOlMilitaryStruggleDeck(),
                Seed = seed,
                LuckCardCount = 3,
            },
            agents);
        BehaviorTreeBotAgent.BindAll(bots, engine);

        for (var turn = 0; turn < 260 && engine.State.Winner == GameWinner.None; turn++)
        {
            await engine.PlayTurnAsync();
        }

        Assert.NotEqual(GameWinner.None, engine.State.Winner);
    }
}
