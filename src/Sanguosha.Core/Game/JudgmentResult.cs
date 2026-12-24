using Sanguosha.Core.Cards;

namespace Sanguosha.Core.Game;

public sealed record JudgmentResult(int CardId, Suit Suit, int Rank)
{
    public CardColor Color => Suit.Color();
}
