namespace Blackjack.Game;

public sealed class BlackjackTableState
{
    public BlackjackRules Rules { get; set; } = new();
    public Shoe Shoe { get; set; } = new();
    public decimal Bankroll { get; set; } = 500m;
    public BlackjackRound? Round { get; set; }
    public List<int> CountedCardIndices { get; set; } = [];
    public int NextComputerNameIndex { get; set; }
}

public sealed class BlackjackSimulator
{
    private static readonly string[] PlayerNames = ["Avery", "Blake", "Casey", "Drew", "Ellis", "Finley", "Harper", "Jordan", "Kai", "Logan", "Morgan", "Parker", "Quinn", "Riley", "Rowan", "Sage", "Taylor", "Val"];
    private readonly ICardRandomSource randomSource;
    private readonly StrategyAdvisor advisor;

    private List<ComputerPlayer> CreateComputerPlayers(BlackjackTableState table, decimal wager)
    {
        var players = new List<ComputerPlayer>(2);
        for (var index = 0; index < 2; index++)
        {
            var name = PlayerNames[(table.NextComputerNameIndex + index) % PlayerNames.Length];
            players.Add(new ComputerPlayer { Name = name, Hands = [new Hand { Wager = wager }] });
        }

        table.NextComputerNameIndex = (table.NextComputerNameIndex + 2) % PlayerNames.Length;
        return players;
    }

    public BlackjackSimulator(ICardRandomSource randomSource)
    {
        this.randomSource = randomSource;
        advisor = new StrategyAdvisor();
    }

    public BlackjackTableState CreateTable(BlackjackRules? rules = null)
    {
        var selectedRules = rules ?? new BlackjackRules();
        return new BlackjackTableState
        {
            Rules = selectedRules,
            Shoe = Shoe.Create(selectedRules.DeckCount, randomSource)
        };
    }

    public void StartRound(BlackjackTableState table, decimal wager, decimal trueCount = 0m)
    {
        if (table.Round is { IsComplete: false })
        {
            throw new InvalidOperationException("The current round is still in progress.");
        }

        if (wager <= 0 || decimal.Round(wager, 2) != wager || wager > table.Bankroll)
        {
            throw new ArgumentOutOfRangeException(nameof(wager), "Enter a valid wager within your available practice bankroll.");
        }

        if (table.Shoe.Remaining < 52)
        {
            table.Shoe = Shoe.Create(table.Rules.DeckCount, randomSource);
            table.CountedCardIndices.Clear();
        }

        if (table.Round?.IsComplete == true && table.CountedCardIndices.Count == 0)
        {
            table.Shoe = Shoe.Create(table.Rules.DeckCount, randomSource);
        }

        var startingBankroll = table.Bankroll;
        table.Bankroll -= wager;
        var round = new BlackjackRound
        {
            Rules = table.Rules,
            StartingBankroll = startingBankroll,
            StartingWager = wager,
            PlayerHands = [new Hand { Wager = wager }],
            ComputerPlayers = CreateComputerPlayers(table, wager)
        };
        for (var cardIndex = 0; cardIndex < 2; cardIndex++)
        {
            round.PlayerHands[0].Cards.Add(table.Shoe.Draw());
            round.DealerCards.Add(table.Shoe.Draw());
        }
        foreach (var computer in round.ComputerPlayers)
        {
            computer.Hands[0].Cards.Add(table.Shoe.Draw());
            computer.Hands[0].Cards.Add(table.Shoe.Draw());
        }
        table.Round = round;

        foreach (var computer in round.ComputerPlayers)
        {
            computer.Hands[0].IsFinished = computer.Hands[0].IsBlackjack;
        }

        if (table.Bankroll <= 0)
        {
            StopRoundForBankruptcy(table);
        }
        else if (round.PlayerHands[0].IsBlackjack || IsDealerBlackjack(round))
        {
            if (IsDealerBlackjack(round))
            {
                round.DealerRevealed = true;
                CompleteRound(table);
            }
            else
            {
                round.PlayerHands[0].IsFinished = true;
                round.AutomatedPlayActive = true;
            }
        }
    }

    public string? AdvanceAutomatedPlay(BlackjackTableState table, decimal trueCount)
    {
        var round = table.Round ?? throw new InvalidOperationException("Start a round first.");
        if (round.IsComplete || !round.AutomatedPlayActive)
        {
            return null;
        }

        while (round.AutomatedPlayerIndex < round.ComputerPlayers.Count)
        {
            var computer = round.ComputerPlayers[round.AutomatedPlayerIndex];
            while (round.AutomatedHandIndex < computer.Hands.Count)
            {
                var hand = computer.Hands[round.AutomatedHandIndex];
                if (hand.IsFinished || hand.IsBlackjack)
                {
                    round.AutomatedHandIndex++;
                    continue;
                }

                var recommended = advisor.Advise(hand, round.DealerCards[0], trueCount, round.Rules).RecommendedAction;
                var action = IsComputerActionAllowed(round, computer, hand, recommended) && recommended is not (PlayerAction.Double or PlayerAction.Surrender)
                    ? recommended
                    : recommended == PlayerAction.Stand ? PlayerAction.Stand : PlayerAction.Hit;
                switch (action)
                {
                    case PlayerAction.Stand:
                        hand.IsFinished = true;
                        round.AutomatedHandIndex++;
                        break;
                    case PlayerAction.Double:
                        hand.Wager *= 2;
                        hand.IsDoubled = true;
                        hand.Cards.Add(table.Shoe.Draw());
                        hand.IsFinished = true;
                        round.AutomatedHandIndex++;
                        break;
                    case PlayerAction.Split:
                        SplitComputerHand(table, computer, round.AutomatedHandIndex, hand);
                        if (hand.IsFinished)
                        {
                            round.AutomatedHandIndex++;
                        }
                        break;
                    case PlayerAction.Surrender:
                        hand.IsSurrendered = true;
                        hand.IsFinished = true;
                        round.AutomatedHandIndex++;
                        break;
                    default:
                        hand.Cards.Add(table.Shoe.Draw());
                        if (hand.IsBust)
                        {
                            hand.IsFinished = true;
                            round.AutomatedHandIndex++;
                        }
                        break;
                }

                return $"{computer.Name} {StrategyAdvisor.Label(action).ToLowerInvariant()}";
            }

            round.AutomatedPlayerIndex++;
            round.AutomatedHandIndex = 0;
        }

        round.DealerRevealed = true;
        round.DealerTurnStarted = true;
        var dealerHasBlackjack = IsDealerBlackjack(round);
        var hasLiveHand = round.PlayerHands.Concat(round.ComputerPlayers.SelectMany(player => player.Hands))
            .Any(hand => !hand.IsBust && !hand.IsSurrendered);
        if (!dealerHasBlackjack && hasLiveHand &&
            (round.DealerValue < 17 || (round.DealerValue == 17 && round.Rules.DealerHitsSoft17 && IsSoft(round.DealerCards))))
        {
            round.DealerCards.Add(table.Shoe.Draw());
            if (round.DealerValue >= 17 && !(round.DealerValue == 17 && round.Rules.DealerHitsSoft17 && IsSoft(round.DealerCards)))
            {
                CompleteRound(table);
            }

            return "Dealer draws";
        }

        CompleteRound(table);
        return "Dealer stands";
    }

    public void Act(BlackjackTableState table, PlayerAction action, decimal trueCount = 0m)
    {
        var round = table.Round ?? throw new InvalidOperationException("Start a round first.");
        var hand = round.ActiveHand ?? throw new InvalidOperationException("There is no active hand.");
        if (!IsActionAllowed(table, action))
        {
            throw new InvalidOperationException("That action is not available for this hand.");
        }

        switch (action)
        {
            case PlayerAction.Hit:
                hand.Cards.Add(table.Shoe.Draw());
                if (hand.IsBust)
                {
                    hand.IsFinished = true;
                    AdvanceOrComplete(table, trueCount);
                }
                break;
            case PlayerAction.Stand:
                hand.IsFinished = true;
                AdvanceOrComplete(table, trueCount);
                break;
            case PlayerAction.Double:
                table.Bankroll -= hand.Wager;
                hand.Wager *= 2;
                hand.IsDoubled = true;
                hand.Cards.Add(table.Shoe.Draw());
                hand.IsFinished = true;
                AdvanceOrComplete(table, trueCount);
                break;
            case PlayerAction.Split:
                SplitHand(table, round, hand, trueCount);
                break;
            case PlayerAction.Surrender:
                hand.IsSurrendered = true;
                hand.IsFinished = true;
                table.Bankroll += hand.Wager / 2;
                AdvanceOrComplete(table, trueCount);
                break;
        }

        if (table.Bankroll <= 0)
        {
            StopRoundForBankruptcy(table);
        }
    }

    public void StopRoundForBankruptcy(BlackjackTableState table)
    {
        var round = table.Round ?? throw new InvalidOperationException("Start a round first.");
        round.DealerRevealed = true;
        round.AutomatedPlayActive = false;
        round.IsComplete = true;
        round.Outcome = RoundOutcome.Loss;
        round.NetResult = table.Bankroll - round.StartingBankroll;
        round.ResultMessage = "Your practice bankroll is empty. Start a new session to play again.";
        foreach (var hand in round.PlayerHands.Concat(round.ComputerPlayers.SelectMany(player => player.Hands)))
        {
            hand.IsFinished = true;
        }
    }

    public bool IsActionAllowed(BlackjackTableState table, PlayerAction action)
    {
        var round = table.Round;
        var hand = round?.ActiveHand;
        if (round is null || hand is null)
        {
            return false;
        }

        return action switch
        {
            PlayerAction.Hit => true,
            PlayerAction.Stand => true,
            PlayerAction.Double => false,
            PlayerAction.Split => hand.CanSplit && round.PlayerHands.Count < round.Rules.MaximumSplitHands && table.Bankroll >= hand.Wager,
            PlayerAction.Surrender => false,
            _ => false
        };
    }

    public void Configure(BlackjackTableState table, BlackjackRules rules)
    {
        if (table.Round is { IsComplete: false })
        {
            throw new InvalidOperationException("Finish the current hand before changing table rules.");
        }

        ArgumentNullException.ThrowIfNull(rules);
        if (rules.DeckCount is < 1 or > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(rules), "Choose between one and eight decks.");
        }

        if (rules.BlackjackPayout is not (1.2m or 1.5m))
        {
            throw new ArgumentOutOfRangeException(nameof(rules), "Choose a 3:2 or 6:5 blackjack payout.");
        }

        if (rules.MaximumSplitHands is < 2 or > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(rules), "Choose a maximum of two to four split hands.");
        }

        table.Rules = new BlackjackRules
        {
            DeckCount = rules.DeckCount,
            DealerHitsSoft17 = rules.DealerHitsSoft17,
            BlackjackPayout = rules.BlackjackPayout,
            MaximumSplitHands = rules.MaximumSplitHands,
            AllowDoubleAfterSplit = rules.AllowDoubleAfterSplit,
            AllowSurrender = rules.AllowSurrender
        };
        table.Shoe = Shoe.Create(table.Rules.DeckCount, randomSource);
        table.CountedCardIndices.Clear();
        table.Round = null;
    }

    public void Reset(BlackjackTableState table)
    {
        var rules = table.Rules;
        table.Rules = new BlackjackRules
        {
            DeckCount = rules.DeckCount,
            DealerHitsSoft17 = rules.DealerHitsSoft17,
            BlackjackPayout = rules.BlackjackPayout,
            MaximumSplitHands = rules.MaximumSplitHands,
            AllowDoubleAfterSplit = rules.AllowDoubleAfterSplit,
            AllowSurrender = rules.AllowSurrender
        };
        table.Shoe = Shoe.Create(table.Rules.DeckCount, randomSource);
        table.CountedCardIndices.Clear();
        table.Bankroll = 500m;
        table.Round = null;
    }

    private void SplitHand(BlackjackTableState table, BlackjackRound round, Hand hand, decimal trueCount)
    {
        table.Bankroll -= hand.Wager;
        var secondCard = hand.Cards[1];
        hand.Cards.RemoveAt(1);
        hand.IsSplitHand = true;
        var newHand = new Hand
        {
            Cards = [secondCard],
            Wager = hand.Wager,
            IsSplitHand = true
        };
        round.PlayerHands.Insert(round.ActiveHandIndex + 1, newHand);
        hand.Cards.Add(table.Shoe.Draw());
        newHand.Cards.Add(table.Shoe.Draw());

        if (hand.Cards[0].Rank == 1)
        {
            hand.IsFinished = true;
            newHand.IsFinished = true;
            AdvanceOrComplete(table, trueCount);
        }
    }

    private void AdvanceOrComplete(BlackjackTableState table, decimal trueCount)
    {
        var round = table.Round!;
        while (round.ActiveHandIndex < round.PlayerHands.Count && round.PlayerHands[round.ActiveHandIndex].IsFinished)
        {
            round.ActiveHandIndex++;
        }

        if (round.ActiveHandIndex >= round.PlayerHands.Count)
        {
            if (IsDealerBlackjack(round))
            {
                CompleteRound(table);
            }
            else
            {
                round.AutomatedPlayActive = true;
            }
        }
    }

    private void CompleteRound(BlackjackTableState table)
    {
        var round = table.Round!;
        var dealerHasBlackjack = IsDealerBlackjack(round);
        round.DealerRevealed = true;
        foreach (var hand in round.PlayerHands)
        {
            if (hand.IsSurrendered || hand.IsBust)
            {
                continue;
            }

            if (hand.IsBlackjack && !dealerHasBlackjack)
            {
                table.Bankroll += hand.Wager * (1 + round.Rules.BlackjackPayout);
            }
            else if (dealerHasBlackjack)
            {
                if (hand.IsBlackjack)
                {
                    table.Bankroll += hand.Wager;
                }
            }
            else if (round.DealerValue > 21 || hand.Value > round.DealerValue)
            {
                table.Bankroll += hand.Wager * 2;
            }
            else if (hand.Value == round.DealerValue)
            {
                table.Bankroll += hand.Wager;
            }
        }

        round.NetResult = table.Bankroll - round.StartingBankroll;
        round.Outcome = round.NetResult switch
        {
            > 0 => RoundOutcome.Win,
            < 0 => RoundOutcome.Loss,
            _ => RoundOutcome.Push
        };
        round.IsComplete = true;
        round.AutomatedPlayActive = false;
        round.ResultMessage = BuildResult(round, dealerHasBlackjack);
    }

    private static bool IsComputerActionAllowed(BlackjackRound round, ComputerPlayer computer, Hand hand, PlayerAction action) => action switch
    {
        PlayerAction.Hit or PlayerAction.Stand => true,
        PlayerAction.Double => hand.Cards.Count == 2 && (!hand.IsSplitHand || round.Rules.AllowDoubleAfterSplit),
        PlayerAction.Split => hand.CanSplit && computer.Hands.Count < round.Rules.MaximumSplitHands,
        PlayerAction.Surrender => round.Rules.AllowSurrender && computer.Hands.Count == 1 && hand.Cards.Count == 2,
        _ => false
    };

    private static void SplitComputerHand(BlackjackTableState table, ComputerPlayer computer, int handIndex, Hand hand)
    {
        var secondCard = hand.Cards[1];
        hand.Cards.RemoveAt(1);
        hand.IsSplitHand = true;
        var splitHand = new Hand
        {
            Cards = [secondCard],
            Wager = hand.Wager,
            IsSplitHand = true
        };
        computer.Hands.Insert(handIndex + 1, splitHand);
        hand.Cards.Add(table.Shoe.Draw());
        splitHand.Cards.Add(table.Shoe.Draw());

        if (hand.Cards[0].Rank == 1)
        {
            hand.IsFinished = true;
            splitHand.IsFinished = true;
        }
    }

    private static string BuildResult(BlackjackRound round, bool dealerHasBlackjack)
    {
        if (round.PlayerHands.All(hand => hand.IsSurrendered))
        {
            return "You surrendered. Half of the wager was returned.";
        }

        if (dealerHasBlackjack)
        {
            return round.PlayerHands.Any(hand => hand.IsBlackjack)
                ? "Both you and the dealer have blackjack. Push."
                : "Dealer blackjack. The dealer wins.";
        }

        if (round.PlayerHands.All(hand => hand.IsBust || hand.IsSurrendered) && round.PlayerHands.Any(hand => hand.IsBust))
        {
            return "Your hand busted. The dealer wins.";
        }

        if (round.PlayerHands.Any(hand => hand.IsBust))
        {
            return "One or more player hands busted. The remaining hands were settled against the dealer.";
        }

        var wins = round.PlayerHands.Count(hand => !hand.IsBust && !hand.IsSurrendered && (round.DealerValue > 21 || hand.Value > round.DealerValue));
        var losses = round.PlayerHands.Count(hand => hand.IsBust || (!hand.IsSurrendered && hand.Value < round.DealerValue && round.DealerValue <= 21));
        if (wins > 0 && losses == 0) return "You win!";
        if (losses > 0 && wins == 0) return "Dealer wins this round.";
        if (wins == 0 && losses == 0) return "Push. Your wager was returned.";
        return "Round complete. Some hands won and some lost.";
    }

    private static bool IsDealerBlackjack(BlackjackRound round) =>
        round.DealerCards.Count == 2 && round.DealerValue == 21;

    private static bool IsSoft(List<Card> cards)
    {
        var total = cards.Sum(card => card.Value);
        return cards.Any(card => card.Rank == 1) && total + 10 <= 21;
    }
}
