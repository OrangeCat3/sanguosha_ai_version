using System.Text.Json;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Net;

namespace Sanguosha.Core.Tests;

public class NetworkingTests
{
    private static readonly Identity[] FivePlayerIdentities =
    [
        Identity.Lord, Identity.Loyalist, Identity.Rebel, Identity.Rebel, Identity.Renegade,
    ];

    [Fact]
    public void Game_view_only_contains_the_viewers_hand_and_allowed_identities()
    {
        var fixture = TestGames.NewGame(players: 5, deckSize: 100, identities: FivePlayerIdentities);
        var state = fixture.Engine.State;

        // Put one public equipment card on player 1 so equipment rendering is covered.
        var equippedCardId = state.Player(1).Hand[0];
        state.Player(1).Hand.RemoveAt(0);
        state.Player(1).Equipment[EquipSlot.Armor] = equippedCardId;

        var view = GameViewBuilder.Create(state, viewerPlayerId: 1);

        Assert.Equal(1, view.ViewerPlayerId);
        Assert.Equal(state.Player(1).Hand, view.Hand.Select(card => card.CardId).ToArray());
        Assert.Equal(state.Player(1).Hand.Count, view.Hand.Count);
        Assert.All(view.Hand, card =>
        {
            Assert.Equal(CardCatalog.Get(card.DefinitionId).Name, card.Name);
            Assert.InRange(card.Rank, 1, 13);
        });

        Assert.Equal(5, view.Players.Count);
        Assert.Equal("Lord", view.Players.Single(player => player.Id == 0).Identity);
        Assert.Equal("Loyalist", view.Players.Single(player => player.Id == 1).Identity);
        Assert.Null(view.Players.Single(player => player.Id == 2).Identity);
        Assert.Null(view.Players.Single(player => player.Id == 3).Identity);
        Assert.Null(view.Players.Single(player => player.Id == 4).Identity);
        Assert.Equal(3, view.Players.Single(player => player.Id == 1).HandCount);
        Assert.Equal(4, view.Players.Single(player => player.Id == 2).HandCount);
        Assert.Empty(view.Players.Single(player => player.Id == 2).Equipment);

        var equipped = Assert.Single(view.Players.Single(player => player.Id == 1).Equipment);
        Assert.Equal(equippedCardId, equipped.CardId);
        Assert.Equal("Armor", equipped.Slot);
        Assert.Equal(80, view.DrawPileCount); // count is public, order is not in the DTO
        Assert.Equal(0, view.Winner);
        Assert.Contains(equippedCardId, view.KnownCards.Keys);
        Assert.All(view.Hand, card => Assert.Contains(card.CardId, view.KnownCards.Keys));
        Assert.DoesNotContain(state.Player(2).Hand[0], view.KnownCards.Keys); // other player's hand stays hidden

        // A revealed identity becomes visible to everyone; the viewer's own view still works.
        state.Player(2).IdentityRevealed = true;
        var afterReveal = GameViewBuilder.Create(state, viewerPlayerId: 1);
        Assert.Equal("Rebel", afterReveal.Players.Single(player => player.Id == 2).Identity);

        var ownView = GameViewBuilder.Create(state, viewerPlayerId: 2);
        Assert.Equal(state.Player(2).Hand, ownView.Hand.Select(card => card.CardId).ToArray());
        Assert.Equal("Rebel", ownView.Players.Single(player => player.Id == 2).Identity);
    }

    [Fact]
    public void Game_view_reveals_every_identity_after_the_winner_is_decided()
    {
        var fixture = TestGames.NewGame(players: 5, deckSize: 100, identities: FivePlayerIdentities);
        var state = fixture.Engine.State;
        var before = GameViewBuilder.Create(state, viewerPlayerId: 1);
        Assert.Contains(before.Players, player => player.Identity is null);

        state.Winner = GameWinner.RebelSide;
        var after = GameViewBuilder.Create(state, viewerPlayerId: 1);
        Assert.All(after.Players, player => Assert.NotNull(player.Identity));
        Assert.Equal("Rebel", after.Players.Single(player => player.Id == 2).Identity);
        Assert.Equal("Loyalist", after.Players.Single(player => player.Id == 1).Identity);
        Assert.Equal("Renegade", after.Players.Single(player => player.Id == 4).Identity);
    }

    [Fact]
    public void Decision_requests_roundtrip_through_json_with_polymorphism()
    {
        DecisionRequest chooseCards = new ChooseCardsRequest
        {
            PlayerId = 1,
            Prompt = "请弃置一张牌",
            CandidateCardIds = [5, 6, 7],
            MinCount = 1,
            MaxCount = 2,
            AllowCancel = true,
        };
        var decodedCards = RoundTrip(chooseCards);
        var cards = Assert.IsType<ChooseCardsRequest>(decodedCards);
        Assert.Equal(1, cards.PlayerId);
        Assert.Equal("请弃置一张牌", cards.Prompt);
        Assert.Equal(new[] { 5, 6, 7 }, cards.CandidateCardIds.ToArray());
        Assert.Equal(1, cards.MinCount);
        Assert.Equal(2, cards.MaxCount);
        Assert.True(cards.AllowCancel);

        DecisionRequest chooseOption = new ChooseOptionRequest
        {
            PlayerId = 2,
            Prompt = "是否发动技能？",
            Options = [new DecisionOption("yes", "发动"), new DecisionOption("no", "不发动")],
            AllowCancel = true,
        };
        var option = Assert.IsType<ChooseOptionRequest>(RoundTrip(chooseOption));
        Assert.Equal(new[] { "yes", "no" }, option.Options.Select(item => item.Id).ToArray());
        Assert.Equal("发动", option.Options[0].Label);

        DecisionRequest chooseTarget = new ChooseTargetCardRequest
        {
            PlayerId = 0,
            Prompt = "选择一张牌",
            TargetPlayerId = 3,
            Options =
            [
                new TargetCardOption { Id = "hand:0", Zone = TargetCardZone.Hand, Index = 0, Label = "手牌 1" },
                new TargetCardOption
                {
                    Id = "equipment:Weapon", Zone = TargetCardZone.Equipment, EquipSlot = EquipSlot.Weapon,
                    CardId = 12, Label = "装备区【青釭剑】",
                },
            ],
        };
        var target = Assert.IsType<ChooseTargetCardRequest>(RoundTrip(chooseTarget));
        Assert.Equal(3, target.TargetPlayerId);
        Assert.Equal(2, target.Options.Count);
        Assert.Equal(TargetCardZone.Hand, target.Options[0].Zone);
        Assert.Null(target.Options[0].CardId);
        Assert.Equal(EquipSlot.Weapon, target.Options[1].EquipSlot);
        Assert.Equal(12, target.Options[1].CardId);

        DecisionRequest playPhase = new PlayPhaseRequest
        {
            PlayerId = 0,
            Prompt = "出牌阶段",
            Options =
            [
                new PlayOption
                {
                    Id = "card:2:targets:1:zhangba",
                    Kind = PlayOptionKind.UseCard,
                    CardId = 2,
                    ExtraCardIds = [3],
                    Variant = "zhangba",
                    TargetIds = [1],
                    CardName = "杀",
                    Label = "丈八蛇矛",
                },
                new PlayOption { Id = "__end__", Kind = PlayOptionKind.EndPhase, Label = "结束出牌阶段" },
            ],
        };
        var play = Assert.IsType<PlayPhaseRequest>(RoundTrip(playPhase));
        Assert.Equal(2, play.Options.Count);
        Assert.Equal(PlayOptionKind.UseCard, play.Options[0].Kind);
        Assert.Equal(new[] { 3 }, play.Options[0].ExtraCardIds.ToArray());
        Assert.Equal("zhangba", play.Options[0].Variant);
        Assert.Equal(new[] { 1 }, play.Options[0].TargetIds.ToArray());
        Assert.Equal(PlayOptionKind.EndPhase, play.Options[1].Kind);
    }

    [Fact]
    public void Player_decision_roundtrips_through_json()
    {
        var envelope = NetProtocol.Create(
            MessageTypes.DecisionResponse,
            new PlayerDecision { CardIds = [3, 4], PlayerIds = [2], OptionId = "yes", Canceled = false });
        var restored = NetProtocol.FromJson(envelope.ToJson()).Read<PlayerDecision>();

        Assert.NotNull(restored);
        Assert.Equal(new[] { 3, 4 }, restored!.CardIds.ToArray());
        Assert.Equal(new[] { 2 }, restored.PlayerIds.ToArray());
        Assert.Equal("yes", restored.OptionId);
        Assert.False(restored.Canceled);
    }

    [Fact]
    public void Game_view_roundtrips_through_json()
    {
        var fixture = TestGames.NewGame(players: 5, deckSize: 100, identities: FivePlayerIdentities);
        var state = fixture.Engine.State;
        var view = GameViewBuilder.Create(state, 1);
        var restored = NetProtocol.FromJson(NetProtocol.Create("view", view).ToJson()).Read<GameView>();

        Assert.NotNull(restored);
        Assert.Equal(view.ViewerPlayerId, restored!.ViewerPlayerId);
        Assert.Equal(view.Hand.Select(card => card.CardId), restored.Hand.Select(card => card.CardId));
        Assert.Equal(view.Players.Count, restored.Players.Count);
        Assert.Equal(view.Players[1].Identity, restored.Players[1].Identity);
        Assert.Equal(JsonSerializer.Serialize(view, NetProtocol.JsonOptions), JsonSerializer.Serialize(restored, NetProtocol.JsonOptions));
    }

    [Fact]
    public async Task In_memory_transport_delivers_messages_and_reports_peer_close()
    {
        await using var pair = InMemoryConnectionPair.Create();
        var envelope = new NetEnvelope { Type = "hello", Data = "{\"name\":\"tester\"}" };

        await pair.A.SendAsync(envelope);
        var received = await pair.B.ReceiveAsync();
        Assert.NotNull(received);
        Assert.Equal("hello", received!.Type);
        Assert.Equal(envelope.Data, received.Data);

        await pair.A.DisposeAsync();
        Assert.Null(await pair.B.ReceiveAsync());
    }

    [Fact]
    public async Task Tcp_transport_exchanges_envelopes_over_loopback()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var listener = new TcpJsonListener(0);

        var acceptTask = listener.AcceptAsync(timeout.Token);
        await using var client = await TcpJsonClient.ConnectAsync("127.0.0.1", listener.Port, timeout.Token);
        await using var server = await acceptTask;

        var hello = new NetEnvelope { Type = "hello", Data = "{\"name\":\"张三\"}" };
        await client.SendAsync(hello, timeout.Token);
        var received = await server.ReceiveAsync(timeout.Token);
        Assert.NotNull(received);
        Assert.Equal("hello", received!.Type);
        Assert.Equal(hello.Data, received.Data);

        var welcome = new NetEnvelope { Type = "welcome", Data = "{\"seat\":1}" };
        await server.SendAsync(welcome, timeout.Token);
        var reply = await client.ReceiveAsync(timeout.Token);
        Assert.NotNull(reply);
        Assert.Equal("welcome", reply!.Type);
        Assert.Equal(welcome.Data, reply.Data);

        await client.DisposeAsync();
        Assert.Null(await server.ReceiveAsync(timeout.Token));
    }

    [Fact]
    public async Task Remote_player_agent_sends_request_and_returns_the_clients_decision()
    {
        await using var pair = InMemoryConnectionPair.Create();
        await using var remote = new RemotePlayerAgent(pair.A);
        var receivedTask = Task.Run(async () =>
        {
            var requestEnvelope = await pair.B.ReceiveAsync();
            await pair.B.SendAsync(new NetEnvelope { Type = MessageTypes.StateView, Data = "{}" });
            return requestEnvelope;
        });

        DecisionRequest request = new ChooseCardsRequest
        {
            PlayerId = 1,
            Prompt = "请打出一张【闪】",
            CandidateCardIds = [5, 6],
            AllowCancel = true,
        };
        var decisionTask = remote.DecideAsync(request).AsTask();

        var envelope = await receivedTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull(envelope);
        Assert.Equal(MessageTypes.DecisionRequest, envelope!.Type);
        var decoded = Assert.IsType<ChooseCardsRequest>(envelope.Read<DecisionRequest>());
        Assert.Equal("请打出一张【闪】", decoded.Prompt);
        Assert.Equal(new[] { 5, 6 }, decoded.CandidateCardIds.ToArray());

        await pair.B.SendAsync(NetProtocol.Create(
            MessageTypes.DecisionResponse,
            new PlayerDecision { CardIds = [6], Canceled = false }));
        var decision = await decisionTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(new[] { 6 }, decision.CardIds.ToArray());
        Assert.False(decision.Canceled);
    }

    [Fact]
    public async Task Remote_player_agent_fails_pending_decision_on_disconnect()
    {
        await using var pair = InMemoryConnectionPair.Create();
        await using var remote = new RemotePlayerAgent(pair.A);
        DecisionRequest request = new ChooseOptionRequest
        {
            PlayerId = 0,
            Prompt = "是否发动技能？",
            Options = [new DecisionOption("yes", "发动"), new DecisionOption("no", "不发动")],
        };

        var decisionTask = remote.DecideAsync(request).AsTask();
        var envelope = await pair.B.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull(envelope);

        await pair.B.DisposeAsync();
        await Assert.ThrowsAsync<IOException>(async () => await decisionTask.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task Network_lobby_propagates_turn_timer_seconds_on_join_and_reconnect()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var lobby = new NetworkLobby(port: 0, maxClients: 2, turnTimerSeconds: 20);

        var acceptTask = lobby.AcceptAsync(timeout.Token);
        await using var joined = await RemoteGameClient.ConnectAsync(
            "127.0.0.1",
            lobby.Port,
            "测试玩家",
            timeout.Token,
            "caocao");
        var lobbyClient = await acceptTask;

        Assert.Equal(20, lobby.TurnTimerSeconds);
        Assert.Equal(20, joined.TurnTimerSeconds);
        Assert.Equal(lobbyClient.PlayerId, joined.PlayerId);

        var reconnectAcceptTask = lobby.AcceptReconnectAsync(timeout.Token);
        await using var reconnected = await RemoteGameClient.ReconnectAsync(
            "127.0.0.1",
            lobby.Port,
            joined.ReconnectToken,
            timeout.Token);
        await reconnectAcceptTask;

        Assert.Equal(20, reconnected.TurnTimerSeconds);
        Assert.Equal(joined.PlayerId, reconnected.PlayerId);
    }

    private static DecisionRequest RoundTrip(DecisionRequest request)
    {
        var envelope = NetProtocol.Create(MessageTypes.DecisionRequest, request);
        var decoded = NetProtocol.FromJson(envelope.ToJson()).Read<DecisionRequest>();
        Assert.NotNull(decoded);
        return decoded!;
    }
}
