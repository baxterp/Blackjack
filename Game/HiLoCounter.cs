namespace Blackjack.Game;

public sealed class HiLoCounter
{
    public int RunningCount { get; set; }
    public int CardsSeen { get; set; }
    public int DeckCount { get; set; } = 6;

    public decimal DecksRemaining => Math.Max(0.25m, DeckCount - CardsSeen / 52m);
    public decimal TrueCount => decimal.Round(RunningCount / DecksRemaining, 1, MidpointRounding.AwayFromZero);

    public void Record(Card card)
    {
        RunningCount += card.Rank switch
        {
            >= 2 and <= 6 => 1,
            1 or >= 10 => -1,
            _ => 0
        };
        CardsSeen++;
    }

    public void Reset(int deckCount)
    {
        RunningCount = 0;
        CardsSeen = 0;
        DeckCount = deckCount;
    }
}
