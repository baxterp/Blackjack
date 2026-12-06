using System.Text.Json.Serialization;

namespace Blackjack.Game;

public enum Suit
{
    Clubs,
    Diamonds,
    Hearts,
    Spades
}

public enum PlayerAction
{
    Hit,
    Stand,
    Double,
    Split,
    Surrender
}

public enum RoundOutcome
{
    Pending,
    Win,
    Loss,
    Push
}

public interface ICardRandomSource
{
    int Next(int maxValue);
}

public sealed class SystemCardRandomSource : ICardRandomSource
{
    public int Next(int maxValue) => Random.Shared.Next(maxValue);
}

public sealed class DeterministicCardRandomSource : ICardRandomSource
{
    public int Next(int maxValue) => Math.Max(0, maxValue - 5);
}

public sealed class Card
{
    public int Rank { get; set; }
    public Suit Suit { get; set; }
    public int ShoeIndex { get; set; }

    [JsonIgnore]
    public int Value => Math.Min(Rank, 10);

    public string DisplayName => Rank switch
    {
        1 => "A",
        11 => "J",
        12 => "Q",
        13 => "K",
        _ => Rank.ToString()
    };

    public string Symbol => Suit switch
    {
        Suit.Clubs => "♣",
        Suit.Diamonds => "♦",
        Suit.Hearts => "♥",
        _ => "♠"
    };

    public bool IsRed => Suit is Suit.Diamonds or Suit.Hearts;
}

public sealed class Hand
{
    public List<Card> Cards { get; set; } = [];
    public decimal Wager { get; set; }
    public bool IsFinished { get; set; }
    public bool IsDoubled { get; set; }
    public bool IsSplitHand { get; set; }
    public bool IsSurrendered { get; set; }

    [JsonIgnore]
    public int Value
    {
        get
        {
            var total = Cards.Sum(card => card.Value);
            if (Cards.Any(card => card.Rank == 1) && total + 10 <= 21)
            {
                total += 10;
            }

            return total;
        }
    }

    [JsonIgnore]
    public bool IsSoft => Cards.Any(card => card.Rank == 1) && Cards.Sum(card => card.Value) + 10 <= 21;

    [JsonIgnore]
    public bool IsBlackjack => !IsSplitHand && Cards.Count == 2 && Value == 21;

    [JsonIgnore]
    public bool IsBust => Value > 21;

    [JsonIgnore]
    public bool CanSplit => Cards.Count == 2 && Cards[0].Value == Cards[1].Value;
}

public sealed class ComputerPlayer
{
    public string Name { get; set; } = string.Empty;
    public List<Hand> Hands { get; set; } = [];
}

public sealed class BlackjackRules
{
    public int DeckCount { get; set; } = 6;
    public bool DealerHitsSoft17 { get; set; }
    public decimal BlackjackPayout { get; set; } = 1.5m;
    public int MaximumSplitHands { get; set; } = 4;
    public bool AllowDoubleAfterSplit { get; set; } = true;
    public bool AllowSurrender { get; set; } = true;
}

public sealed class Shoe
{
    public List<Card> Cards { get; set; } = [];
    public int NextIndex { get; set; }

    [JsonIgnore]
    public int Remaining => Cards.Count - NextIndex;

    public Card Draw()
    {
        if (NextIndex >= Cards.Count)
        {
            throw new InvalidOperationException("The shoe is empty.");
        }

        return Cards[NextIndex++];
    }

    public static Shoe Create(int deckCount, ICardRandomSource randomSource)
    {
        var cards = new List<Card>(deckCount * 52);
        for (var deck = 0; deck < deckCount; deck++)
        {
            foreach (var suit in Enum.GetValues<Suit>())
            {
                for (var rank = 1; rank <= 13; rank++)
                {
                    cards.Add(new Card { Rank = rank, Suit = suit });
                }
            }
        }

        for (var i = cards.Count - 1; i > 0; i--)
        {
            var swapIndex = randomSource.Next(i + 1);
            (cards[i], cards[swapIndex]) = (cards[swapIndex], cards[i]);
        }

        for (var i = 0; i < cards.Count; i++)
        {
            cards[i].ShoeIndex = i;
        }

        return new Shoe { Cards = cards };
    }
}

public sealed class BlackjackRound
{
    public BlackjackRules Rules { get; set; } = new();
    public Shoe Shoe { get; set; } = new();
    public List<Hand> PlayerHands { get; set; } = [];
    public List<ComputerPlayer> ComputerPlayers { get; set; } = [];
    public List<Card> DealerCards { get; set; } = [];
    public decimal StartingBankroll { get; set; }
    public decimal StartingWager { get; set; }
    public decimal NetResult { get; set; }
    public RoundOutcome Outcome { get; set; }
    public int ActiveHandIndex { get; set; }
    public bool IsComplete { get; set; }
    public bool DealerRevealed { get; set; }
    public bool AutomatedPlayActive { get; set; }
    public int AutomatedPlayerIndex { get; set; }
    public int AutomatedHandIndex { get; set; }
    public bool DealerTurnStarted { get; set; }
    public string? ResultMessage { get; set; }

    [JsonIgnore]
    public Hand? ActiveHand => !IsComplete && ActiveHandIndex < PlayerHands.Count
        && !PlayerHands[ActiveHandIndex].IsFinished
        ? PlayerHands[ActiveHandIndex]
        : null;

    [JsonIgnore]
    public int DealerValue
    {
        get
        {
            var total = DealerCards.Sum(card => card.Value);
            if (DealerCards.Any(card => card.Rank == 1) && total + 10 <= 21)
            {
                total += 10;
            }

            return total;
        }
    }
}
