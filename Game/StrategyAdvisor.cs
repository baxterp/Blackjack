namespace Blackjack.Game;

public sealed record StrategyAdvice(PlayerAction BasicAction, PlayerAction RecommendedAction, string Explanation, bool UsesCount);

public sealed class StrategyAdvisor
{
    public StrategyAdvice Advise(Hand hand, Card dealerUpCard, decimal trueCount, BlackjackRules rules)
    {
        var basicAction = GetBasicAction(hand, dealerUpCard, rules);
        var countAction = rules.DeckCount == 6
            ? GetCountDeviation(hand, dealerUpCard, trueCount)
            : null;
        var tableDescription = DescribeRules(rules);
        if (countAction is null)
        {
            return new StrategyAdvice(
                basicAction,
                basicAction,
                $"Simplified basic-strategy estimate for {tableDescription}. Hi-Lo deviations use six-deck reference thresholds.",
                false);
        }

        return new StrategyAdvice(
            basicAction,
            countAction.Value.Action,
            $"Basic strategy says {Label(basicAction).ToLowerInvariant()}; at this true count, the selected Hi-Lo deviation says {Label(countAction.Value.Action).ToLowerInvariant()}. {tableDescription}.",
            true);
    }

    public static string Label(PlayerAction action) => action switch
    {
        PlayerAction.Hit => "Hit",
        PlayerAction.Stand => "Stand",
        PlayerAction.Double => "Double",
        PlayerAction.Split => "Split",
        PlayerAction.Surrender => "Surrender",
        _ => action.ToString()
    };

    private static string DescribeRules(BlackjackRules rules)
    {
        var soft17 = rules.DealerHitsSoft17 ? "dealer hits soft 17" : "dealer stands on soft 17";
        var payout = rules.BlackjackPayout == 1.5m ? "3:2" : "6:5";
        var doubleAfterSplit = rules.AllowDoubleAfterSplit ? "double after split allowed" : "double after split disabled";
        var surrender = rules.AllowSurrender ? "surrender allowed" : "surrender disabled";
        return $"Selected table rules: {rules.DeckCount} decks, {soft17}, {payout} blackjack, {doubleAfterSplit}, {surrender}";
    }

    private static PlayerAction GetBasicAction(Hand hand, Card dealerUpCard, BlackjackRules rules)
    {
        var dealer = dealerUpCard.Value == 1 ? 11 : dealerUpCard.Value;
        var total = hand.Value;

        if (hand.CanSplit && rules.MaximumSplitHands > 1)
        {
            var pairValue = hand.Cards[0].Value;
            if (pairValue == 1 || pairValue == 8) return PlayerAction.Split;
            if (pairValue == 9 && dealer is 2 or 3 or 4 or 5 or 6 or 8 or 9) return PlayerAction.Split;
            if (pairValue == 7 && dealer is >= 2 and <= 7) return PlayerAction.Split;
            if (pairValue == 6 && dealer is >= 2 and <= 6) return PlayerAction.Split;
            if (pairValue is 2 or 3 && dealer is >= 2 and <= 7) return PlayerAction.Split;
            if (pairValue == 4 && rules.AllowDoubleAfterSplit && dealer is 5 or 6) return PlayerAction.Split;
        }

        if (hand.IsSoft)
        {
            return total switch
            {
                <= 17 when total <= 14 => dealer is 5 or 6 ? PlayerAction.Double : PlayerAction.Hit,
                15 or 16 => dealer is >= 4 and <= 6 ? PlayerAction.Double : PlayerAction.Hit,
                17 => dealer is >= 3 and <= 6 ? PlayerAction.Double : PlayerAction.Hit,
                18 => dealer is >= 3 and <= 6 || (rules.DealerHitsSoft17 && dealer == 2)
                    ? PlayerAction.Double
                    : dealer is 2 or 7 or 8
                        ? PlayerAction.Stand
                        : PlayerAction.Hit,
                19 when rules.DealerHitsSoft17 && dealer == 6 => PlayerAction.Double,
                _ => PlayerAction.Stand
            };
        }

        if (rules.AllowSurrender && !hand.IsSplitHand && hand.Cards.Count == 2)
        {
            if (total == 16 && dealer is >= 9 and <= 11) return PlayerAction.Surrender;
            if (total == 15 && dealer == 10) return PlayerAction.Surrender;
        }

        return total switch
        {
            <= 8 => PlayerAction.Hit,
            9 => dealer is >= 3 and <= 6 ? PlayerAction.Double : PlayerAction.Hit,
            10 => dealer is >= 2 and <= 9 ? PlayerAction.Double : PlayerAction.Hit,
            11 => dealer is <= 10 ? PlayerAction.Double : PlayerAction.Hit,
            12 => dealer is >= 4 and <= 6 ? PlayerAction.Stand : PlayerAction.Hit,
            <= 16 => dealer is >= 2 and <= 6 ? PlayerAction.Stand : PlayerAction.Hit,
            _ => PlayerAction.Stand
        };
    }

    private static (PlayerAction Action, decimal Threshold)? GetCountDeviation(Hand hand, Card dealerUpCard, decimal trueCount)
    {
        if (hand.IsSoft || hand.CanSplit || hand.IsSplitHand)
        {
            return null;
        }

        var dealer = dealerUpCard.Value == 1 ? 11 : dealerUpCard.Value;
        var total = hand.Value;
        if (total == 16 && dealer == 10 && trueCount >= 0) return (PlayerAction.Stand, 0);
        if (total == 15 && dealer == 10 && trueCount >= 4) return (PlayerAction.Stand, 4);
        if (total == 12 && dealer == 3 && trueCount >= 2) return (PlayerAction.Stand, 2);
        if (total == 12 && dealer == 2 && trueCount >= 3) return (PlayerAction.Stand, 3);
        if (total == 10 && dealer == 10 && trueCount >= 4) return (PlayerAction.Double, 4);
        return null;
    }
}
