using Sanguosha.Core.Cards;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;

namespace Sanguosha.Core.Net;

/// <summary>A card as seen by a specific viewer. Hand cards of other players are never represented.</summary>
public sealed class CardView
{
    public int CardId { get; set; }
    public string DefinitionId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Suit { get; set; }
    public int Rank { get; set; }
    public string? Slot { get; set; }
}

public sealed class PlayerView
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string GeneralId { get; set; } = string.Empty;
    public string GeneralName { get; set; } = string.Empty;
    public int Kingdom { get; set; }
    public int Hp { get; set; }
    public int MaxHp { get; set; }
    public bool Alive { get; set; }
    public bool IsLord { get; set; }
    /// <summary>Visible identity, or null when the viewer is not allowed to know it.</summary>
    public string? Identity { get; set; }
    public int HandCount { get; set; }
    public int MuniuCount { get; set; }
    public bool IsChained { get; set; }
    public bool IsFaceDown { get; set; }
    public int RenMarks { get; set; }
    public int RageMarks { get; set; }
    public int MengyanMarks { get; set; }
    public int StarCount { get; set; }
    public int TianCount { get; set; }
    public int BuquCount { get; set; }
    public int HuashenCount { get; set; }
    public string? ActiveHuashenGeneralName { get; set; }
    public string? ActiveHuashenSkill { get; set; }
    public bool IsKuangfeng { get; set; }
    public bool IsDawu { get; set; }
    public List<string> Skills { get; set; } = [];
    public List<CardView> Equipment { get; set; } = [];
    public List<CardView> JudgmentArea { get; set; } = [];
}

/// <summary>Per-viewer snapshot. Contains public information plus exactly one player's hand.</summary>
public sealed class GameView
{
    public int ViewerPlayerId { get; set; }
    public GameMode Mode { get; set; } = GameMode.Junzheng;
    public int TurnNumber { get; set; }
    public int CurrentPlayerId { get; set; }
    public int Phase { get; set; }
    public int Winner { get; set; }
    public int DrawPileCount { get; set; }
    public int DiscardPileCount { get; set; }
    /// <summary>当前正在结算、已翻开但尚未最终生效的判定牌（供鬼道/鬼才等改判前预览）。</summary>
    public CardView? PendingJudgmentCard { get; set; }
    public int? PendingJudgmentPlayerId { get; set; }
    public string? PendingJudgmentReason { get; set; }
    public List<CardView> Hand { get; set; } = [];
    /// <summary>神诸葛亮“星”牌（只有本人可见）。</summary>
    public List<CardView> StarCards { get; set; } = [];
    /// <summary>宝物【木牛流马】下扣置的牌（只有本人可见）。</summary>
    public List<CardView> MuniuCards { get; set; } = [];
    /// <summary>左慈“化身”武将牌 ID 列表（只有本人可见）。</summary>
    public List<string> HuashenGenerals { get; set; } = [];
    public List<PlayerView> Players { get; set; } = [];
    /// <summary>Cards the viewer is allowed to identify: own hand, public zones and the public discard pile.</summary>
    public Dictionary<int, CardView> KnownCards { get; set; } = [];
}

/// <summary>Builds a filtered snapshot for one viewer. Never include hidden hands, deck order, or full logs.</summary>
public static class GameViewBuilder
{
    public static GameView Create(GameState state, int viewerPlayerId)
    {
        ArgumentNullException.ThrowIfNull(state);
        var viewer = state.Player(viewerPlayerId);

        var view = new GameView
        {
            ViewerPlayerId = viewerPlayerId,
            Mode = state.Mode,
            TurnNumber = state.TurnNumber,
            CurrentPlayerId = state.CurrentPlayerId,
            Phase = (int)state.Phase,
            Winner = (int)state.Winner,
            DrawPileCount = state.DrawPile.Count,
            DiscardPileCount = state.DiscardPile.Count,
            PendingJudgmentCard = state.PendingJudgmentCardId is { } pendingJudgeId &&
                                  state.Cards.ContainsKey(pendingJudgeId)
                ? ToCardView(state.Card(pendingJudgeId))
                : null,
            PendingJudgmentPlayerId = state.PendingJudgmentPlayerId,
            PendingJudgmentReason = state.PendingJudgmentReason,
            Hand = viewer.Hand.Select(cardId => ToCardView(state.Card(cardId))).ToList(),
            StarCards = viewer.StarCards.Select(cardId => ToCardView(state.Card(cardId))).ToList(),
            MuniuCards = viewer.MuniuCards.Select(cardId => ToCardView(state.Card(cardId))).ToList(),
            HuashenGenerals = viewer.HuashenGenerals.ToList(),
        };

        foreach (var player in state.Players)
        {
            var identityVisible = state.Winner != GameWinner.None ||
                                  player.Id == viewerPlayerId ||
                                  player.IdentityRevealed ||
                                  player.IsLord;
            var playerView = new PlayerView
            {
                Id = player.Id,
                Name = player.Name,
                GeneralId = player.GeneralId,
                GeneralName = GeneralCatalog.Get(player.GeneralId).Name,
                Kingdom = (int)player.Kingdom,
                Hp = player.Hp,
                MaxHp = player.MaxHp,
                Alive = player.Alive,
                IsLord = player.IsLord,
                Identity = identityVisible ? player.Identity.ToString() : null,
                HandCount = player.Hand.Count,
                MuniuCount = player.MuniuCards.Count,
                IsChained = player.IsChained,
                IsFaceDown = player.Flags.Contains("翻面"),
                RenMarks = player.RenMarks,
                RageMarks = player.RageMarks,
                MengyanMarks = state.AlivePlayers.Sum(p => p.MengyanMarks.GetValueOrDefault(player.Id, 0)),
                StarCount = player.StarCards.Count,
                TianCount = player.TianCards.Count,
                BuquCount = player.BuquCards.Count,
                HuashenCount = player.HuashenGenerals.Count,
                ActiveHuashenGeneralName = !string.IsNullOrEmpty(player.ActiveHuashenGeneralId) &&
                                           GeneralCatalog.TryGet(player.ActiveHuashenGeneralId, out var huashenGeneral) &&
                                           huashenGeneral is not null
                    ? huashenGeneral.Name
                    : null,
                ActiveHuashenSkill = player.ActiveHuashenSkill,
                IsKuangfeng = state.AlivePlayers.Any(p => p.KuangfengTargets.Contains(player.Id)),
                IsDawu = state.AlivePlayers.Any(p => p.DawuTargets.Contains(player.Id)),
                Skills = player.Skills.ToList(),
            };

            playerView.Equipment = player.Equipment
                .OrderBy(pair => (int)pair.Key)
                .Select(pair => ToCardView(state.Card(pair.Value), pair.Key.ToString()))
                .ToList();
            playerView.JudgmentArea = player.JudgmentArea
                .Select(cardId => ToCardView(state.Card(cardId)))
                .ToList();
            view.Players.Add(playerView);
        }

        foreach (var card in view.Hand)
        {
            view.KnownCards[card.CardId] = card;
        }

        foreach (var card in view.StarCards)
        {
            view.KnownCards[card.CardId] = card;
        }

        foreach (var card in view.MuniuCards)
        {
            view.KnownCards[card.CardId] = card;
        }

        foreach (var playerView in view.Players)
        {
            foreach (var card in playerView.Equipment.Concat(playerView.JudgmentArea))
            {
                view.KnownCards[card.CardId] = card;
            }
        }

        foreach (var cardId in state.ProcessingArea.Concat(state.DiscardPile))
        {
            view.KnownCards.TryAdd(cardId, ToCardView(state.Card(cardId)));
        }

        return view;
    }

    private static CardView ToCardView(CardInstance card, string? slot = null) => new()
    {
        CardId = card.Id,
        DefinitionId = card.DefinitionId,
        Name = CardCatalog.Get(card.DefinitionId).Name,
        Suit = (int)card.Suit,
        Rank = card.Rank,
        Slot = slot,
    };
}
