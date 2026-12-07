using System.Text.Json;
using Blackjack.Game;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Blackjack.Pages;

public sealed class IndexModel(
    BlackjackSimulator simulator,
    StrategyAdvisor advisor) : PageModel
{
    private const string TableKey = "blackjack-table";
    private const string CountKey = "blackjack-count";
    private const string AdviceKey = "blackjack-advice";

    [BindProperty]
    public decimal Wager { get; set; } = 100m;

    [BindProperty]
    public bool AdviceEnabled { get; set; } = true;

    [BindProperty]
    public int DeckCount { get; set; } = 6;

    [BindProperty]
    public bool DealerHitsSoft17 { get; set; }

    [BindProperty]
    public decimal BlackjackPayout { get; set; } = 1.5m;

    [BindProperty]
    public int MaximumSplitHands { get; set; } = 4;

    public decimal Bankroll { get; private set; }
    public int RunningCount { get; private set; }
    public decimal TrueCount { get; private set; }
    public int DecksRemaining { get; private set; }
    public int ShoeCardsRemaining { get; private set; }
    public bool HasRound { get; private set; }
    public bool IsComplete { get; private set; }
    public bool IsBankrupt { get; private set; }
    public bool AutomatedPlayActive { get; private set; }
    public bool DealerHoleHidden { get; private set; }
    public bool IsDealerTurn { get; private set; }
    public string? CurrentComputerPlayerName { get; private set; }
    public int? DealerTotal { get; private set; }
    public string? ResultMessage { get; private set; }
    public decimal NetResult { get; private set; }
    public string OutcomeTitle { get; private set; } = string.Empty;
    public string OutcomeTone { get; private set; } = string.Empty;
    public string ResultHandsTitle { get; private set; } = string.Empty;
    public IReadOnlyList<ResultHandViewModel> ResultHands { get; private set; } = [];
    public string? Message { get; private set; }
    public string? BasicAdvice { get; private set; }
    public string? CountAdvice { get; private set; }
    public string? RecommendedAction { get; private set; }
    public string? AdviceExplanation { get; private set; }
    public bool UsesCountDeviation { get; private set; }
    public bool CanHit { get; private set; }
    public bool CanStand { get; private set; }
    public bool CanSplit { get; private set; }
    public bool CanConfigure { get; private set; }
    public string ActiveRulesSummary { get; private set; } = string.Empty;
    public string DealerSoft17Label { get; private set; } = string.Empty;
    public IReadOnlyList<CardViewModel> DealerCards { get; private set; } = [];
    public IReadOnlyList<HandViewModel> PlayerHands { get; private set; } = [];
    public IReadOnlyList<ComputerPlayerViewModel> ComputerPlayers { get; private set; } = [];

    public void OnGet() => LoadPage();

    public IActionResult OnPostDeal()
    {
        var (table, count) = LoadState();
        if (table.Bankroll <= 0)
        {
            Message = "Your practice bankroll is empty. Start a new session to play again.";
            Populate(table, count);
            return Page();
        }

        if (!ModelState.IsValid)
        {
            Message = "Enter a valid practice wager.";
            Populate(table, count);
            return Page();
        }

        if (Wager > table.Bankroll)
        {
            Wager = table.Bankroll;
            ModelState.Remove(nameof(Wager));
        }

        try
        {
            if (table.Shoe.Remaining < 52)
            {
                count.Reset(table.Rules.DeckCount);
            }

            simulator.StartRound(table, Wager, count.TrueCount);
            RecordRevealedCards(table, count);
            SaveState(table, count);
        }
        catch (InvalidOperationException exception)
        {
            Message = exception.Message;
        }
        catch (ArgumentOutOfRangeException exception)
        {
            Message = exception.Message;
        }

        Populate(table, count);
        return Page();
    }

    public IActionResult OnPostAdvanceAutomatedPlay()
    {
        var (table, count) = LoadState();
        var round = table.Round;
        if (round is null || round.IsComplete || !round.AutomatedPlayActive)
        {
            return BadRequest();
        }

        var action = simulator.AdvanceAutomatedPlay(table, count.TrueCount);
        RecordRevealedCards(table, count);
        SaveState(table, count);
        round = table.Round!;

        return new JsonResult(new
        {
            action,
            isComplete = round.IsComplete,
            dealerTotal = round.DealerRevealed ? round.DealerValue : (int?)null,
            dealerRevealed = round.DealerRevealed,
            dealerCards = round.DealerCards.Take(round.DealerRevealed ? round.DealerCards.Count : 1).Select(ToViewModel),
            players = round.ComputerPlayers.Select(player => new
            {
                player.Name,
                hands = player.Hands.Select(hand => new
                {
                    total = hand.Value,
                    isBust = hand.IsBust,
                    isSurrendered = hand.IsSurrendered,
                    wager = hand.Wager,
                    cards = hand.Cards.Select(ToViewModel)
                })
            }),
            runningCount = count.RunningCount,
            trueCount = count.TrueCount,
            shoeCardsRemaining = table.Shoe.Remaining
        });
    }

    public IActionResult OnPostConfigure()
    {
        var (table, count) = LoadState();
        if (table.Bankroll <= 0)
        {
            return BadRequest();
        }
        if (!ModelState.IsValid)
        {
            Message = "Choose valid values for the table rules.";
            Populate(table, count);
            return Page();
        }

        try
        {
            simulator.Configure(table, new BlackjackRules
            {
                DeckCount = DeckCount,
                DealerHitsSoft17 = DealerHitsSoft17,
                BlackjackPayout = BlackjackPayout,
                MaximumSplitHands = MaximumSplitHands
            });
            count.Reset(table.Rules.DeckCount);
            SaveState(table, count);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            Message = exception.Message;
        }

        Populate(table, count);
        return Page();
    }

    public IActionResult OnPostAction(string action)
    {
        var (table, count) = LoadState();
        if (table.Bankroll <= 0)
        {
            return BadRequest();
        }
        if (!Enum.TryParse<PlayerAction>(action, true, out var selectedAction))
        {
            Message = "Choose a valid action.";
            Populate(table, count);
            return Page();
        }

        try
        {
            simulator.Act(table, selectedAction, count.TrueCount);
            if (table.Bankroll <= 0 && table.Round is { IsComplete: false })
            {
                simulator.StopRoundForBankruptcy(table);
            }
            RecordRevealedCards(table, count);
            SaveState(table, count);
        }
        catch (InvalidOperationException exception)
        {
            Message = exception.Message;
        }

        Populate(table, count);
        return Page();
    }

    public IActionResult OnPostReset()
    {
        var (table, count) = LoadState();
        simulator.Reset(table);
        count.Reset(table.Rules.DeckCount);
        SaveState(table, count);
        Populate(table, count);
        return Page();
    }

    public IActionResult OnPostToggleAdvice(bool enabled)
    {
        AdviceEnabled = enabled;
        HttpContext.Session.SetString(AdviceKey, enabled ? "true" : "false");
        LoadPage();
        return Page();
    }

    private void LoadPage()
    {
        var (table, count) = LoadState();
        AdviceEnabled = HttpContext.Session.GetString(AdviceKey) != "false";
        Populate(table, count);
    }

    private (BlackjackTableState Table, HiLoCounter Count) LoadState()
    {
        var tableJson = HttpContext.Session.GetString(TableKey);
        var table = tableJson is null
            ? simulator.CreateTable()
            : JsonSerializer.Deserialize<BlackjackTableState>(tableJson) ?? simulator.CreateTable();

        var countJson = HttpContext.Session.GetString(CountKey);
        var count = countJson is null
            ? new HiLoCounter { DeckCount = table.Rules.DeckCount }
            : JsonSerializer.Deserialize<HiLoCounter>(countJson) ?? new HiLoCounter { DeckCount = table.Rules.DeckCount };
        return (table, count);
    }

    private void SaveState(BlackjackTableState table, HiLoCounter count)
    {
        HttpContext.Session.SetString(TableKey, JsonSerializer.Serialize(table));
        HttpContext.Session.SetString(CountKey, JsonSerializer.Serialize(count));
    }

    private static void RecordRevealedCards(BlackjackTableState table, HiLoCounter count)
    {
        var round = table.Round;
        if (round is null)
        {
            return;
        }

        var visibleCards = round.PlayerHands.SelectMany(hand => hand.Cards)
            .Concat(round.ComputerPlayers.SelectMany(player => player.Hands).SelectMany(hand => hand.Cards))
            .Concat(round.DealerRevealed ? round.DealerCards : round.DealerCards.Take(1));
        foreach (var card in visibleCards)
        {
            if (table.CountedCardIndices.Contains(card.ShoeIndex))
            {
                continue;
            }

            count.Record(card);
            table.CountedCardIndices.Add(card.ShoeIndex);
        }
    }

    private void Populate(BlackjackTableState table, HiLoCounter count)
    {
        Bankroll = table.Bankroll;
        IsBankrupt = table.Bankroll <= 0;
        RunningCount = count.RunningCount;
        TrueCount = count.TrueCount;
        DecksRemaining = (int)Math.Ceiling(count.DecksRemaining);
        ShoeCardsRemaining = table.Shoe.Remaining;
        DeckCount = table.Rules.DeckCount;
        DealerHitsSoft17 = table.Rules.DealerHitsSoft17;
        BlackjackPayout = table.Rules.BlackjackPayout;
        MaximumSplitHands = table.Rules.MaximumSplitHands;
        CanConfigure = table.Round is null or { IsComplete: true };
        DealerSoft17Label = table.Rules.DealerHitsSoft17 ? "dealer hits soft 17" : "dealer stands on soft 17";
        var deckLabel = table.Rules.DeckCount == 1 ? "deck" : "decks";
        ActiveRulesSummary = $"{table.Rules.DeckCount} {deckLabel} · {DealerSoft17Label} · {FormatPayout(table.Rules.BlackjackPayout)} blackjack · {table.Rules.MaximumSplitHands} split hands max";
        AdviceEnabled = HttpContext.Session.GetString(AdviceKey) != "false";

        var round = table.Round;
        HasRound = round is not null;
        if (round is null)
        {
            return;
        }

        IsComplete = round.IsComplete;
        AutomatedPlayActive = round.AutomatedPlayActive;
        Wager = round.StartingWager;
        DealerHoleHidden = !round.DealerRevealed;
        DealerTotal = round.DealerRevealed ? round.DealerValue : null;
        ResultMessage = round.ResultMessage;
        if (round.IsComplete)
        {
            NetResult = round.NetResult;
            (OutcomeTitle, OutcomeTone) = round.Outcome switch
            {
                RoundOutcome.Win => ("A win at the table", "win"),
                RoundOutcome.Loss => ("The dealer takes this one", "loss"),
                _ => ("An even round", "push")
            };

            var bustHands = round.PlayerHands
                .Select((hand, index) => (Hand: hand, Index: index))
                .Where(item => item.Hand.IsBust)
                .ToList();
            if (bustHands.Count > 0)
            {
                ResultHandsTitle = bustHands.Count == 1 ? "Your bust hand" : "Your bust hands";
                ResultHands = bustHands.Select(item => new ResultHandViewModel(
                    round.PlayerHands.Count > 1 ? $"Your hand {item.Index + 1}" : "Your hand",
                    item.Hand.Value,
                    item.Hand.Cards.Select(ToViewModel).ToList(),
                    "Bust")).ToList();
            }
            else
            {
                var playerWins = round.PlayerHands
                    .Select((hand, index) => (Hand: hand, Index: index))
                    .Where(item => !IsDealerBlackjack(round) && !item.Hand.IsSurrendered && (round.DealerValue > 21 || item.Hand.Value > round.DealerValue || item.Hand.IsBlackjack))
                    .ToList();
                var computerWins = round.ComputerPlayers
                    .SelectMany(player => player.Hands.Select((hand, index) => (Player: player, Hand: hand, Index: index)))
                    .Where(item => !IsDealerBlackjack(round) && !item.Hand.IsSurrendered && !item.Hand.IsBust && (round.DealerValue > 21 || item.Hand.Value > round.DealerValue || item.Hand.IsBlackjack))
                    .ToList();

                if (playerWins.Count + computerWins.Count > 0)
                {
                    ResultHandsTitle = playerWins.Count + computerWins.Count == 1 ? "Winning hand" : "Winning hands";
                    ResultHands = playerWins.Select(item => new ResultHandViewModel(
                        round.PlayerHands.Count > 1 ? $"Your hand {item.Index + 1}" : "Your hand",
                        item.Hand.Value,
                        item.Hand.Cards.Select(ToViewModel).ToList(),
                        "Win"))
                        .Concat(computerWins.Select(item => new ResultHandViewModel(
                            $"{item.Player.Name}{(item.Player.Hands.Count > 1 ? $" · hand {item.Index + 1}" : "")}",
                            item.Hand.Value,
                            item.Hand.Cards.Select(ToViewModel).ToList(),
                            "Win")))
                        .ToList();
                }
                else if (IsDealerBlackjack(round) && round.PlayerHands.Any(hand => hand.IsBlackjack))
                {
                    ResultHandsTitle = "Hands at a push";
                    ResultHands = [
                        new ResultHandViewModel("Dealer", round.DealerValue, round.DealerCards.Select(ToViewModel).ToList(), "Push"),
                        new ResultHandViewModel("Your hand", round.PlayerHands[0].Value, round.PlayerHands[0].Cards.Select(ToViewModel).ToList(), "Push")
                    ];
                }
                else if (round.PlayerHands.Concat(round.ComputerPlayers.SelectMany(player => player.Hands))
                    .Any(hand => !hand.IsSurrendered && (IsDealerBlackjack(round) ? hand.IsBlackjack : hand.Value == round.DealerValue)) && (round.DealerValue <= 21 || IsDealerBlackjack(round)))
                {
                    ResultHandsTitle = "Hands at a push";
                    var playerPushes = round.PlayerHands
                        .Select((hand, index) => (Hand: hand, Index: index))
                        .Where(item => !item.Hand.IsSurrendered && (IsDealerBlackjack(round) ? item.Hand.IsBlackjack : item.Hand.Value == round.DealerValue))
                        .Select(item => new ResultHandViewModel(round.PlayerHands.Count > 1 ? $"Your hand {item.Index + 1}" : "Your hand", item.Hand.Value, item.Hand.Cards.Select(ToViewModel).ToList(), "Push"));
                    var computerPushes = round.ComputerPlayers
                        .SelectMany(player => player.Hands.Select((hand, index) => (Player: player, Hand: hand, Index: index)))
                        .Where(item => !item.Hand.IsSurrendered && (IsDealerBlackjack(round) ? item.Hand.IsBlackjack : item.Hand.Value == round.DealerValue))
                        .Select(item => new ResultHandViewModel($"{item.Player.Name}{(item.Player.Hands.Count > 1 ? $" · hand {item.Index + 1}" : "")}", item.Hand.Value, item.Hand.Cards.Select(ToViewModel).ToList(), "Push"));
                    ResultHands = [new ResultHandViewModel("Dealer", round.DealerValue, round.DealerCards.Select(ToViewModel).ToList(), "Push"), ..playerPushes, ..computerPushes];
                }
                else
                {
                    ResultHandsTitle = "Dealer's winning hand";
                    ResultHands = [new ResultHandViewModel("Dealer", round.DealerValue, round.DealerCards.Select(ToViewModel).ToList(), "Win")];
                }
            }
        }
        DealerCards = round.DealerCards
            .Take(round.DealerRevealed ? round.DealerCards.Count : 1)
            .Select(ToViewModel)
            .ToList();
        PlayerHands = round.PlayerHands.Select((hand, index) => new HandViewModel(
            hand.Cards.Select(ToViewModel).ToList(),
            hand.Value,
            hand.Wager,
            index == round.ActiveHandIndex && !round.IsComplete,
            hand.IsBust,
            hand.IsSurrendered)).ToList();
        ComputerPlayers = round.ComputerPlayers.Select(player => new ComputerPlayerViewModel(
            player.Name,
            player.Hands.Select(hand => new HandViewModel(
                hand.Cards.Select(ToViewModel).ToList(),
                hand.Value,
                hand.Wager,
                false,
                hand.IsBust,
                hand.IsSurrendered)).ToList())).ToList();

        if (!round.IsComplete && round.ActiveHand is null && round.AutomatedPlayActive)
        {
            for (var playerIndex = round.AutomatedPlayerIndex; playerIndex < round.ComputerPlayers.Count; playerIndex++)
            {
                var player = round.ComputerPlayers[playerIndex];
                var handIndex = playerIndex == round.AutomatedPlayerIndex ? round.AutomatedHandIndex : 0;
                if (player.Hands.Skip(handIndex).Any(hand => !hand.IsFinished && !hand.IsBlackjack))
                {
                    CurrentComputerPlayerName = player.Name;
                    break;
                }
            }

            IsDealerTurn = CurrentComputerPlayerName is null;
        }

        var activeHand = round.ActiveHand;
        if (activeHand is null)
        {
            return;
        }

        CanHit = simulator.IsActionAllowed(table, PlayerAction.Hit);
        CanStand = simulator.IsActionAllowed(table, PlayerAction.Stand);
        CanSplit = simulator.IsActionAllowed(table, PlayerAction.Split);

        if (AdviceEnabled && round.DealerCards.Count > 0)
        {
            var advice = advisor.Advise(activeHand, round.DealerCards[0], count.TrueCount, round.Rules);
            BasicAdvice = StrategyAdvisor.Label(advice.BasicAction);
            CountAdvice = StrategyAdvisor.Label(advice.RecommendedAction);
            RecommendedAction = advice.RecommendedAction.ToString();
            AdviceExplanation = advice.Explanation;
            UsesCountDeviation = advice.UsesCount;
        }
    }

    private static CardViewModel ToViewModel(Card card) =>
        new(card.DisplayName, card.Symbol, card.IsRed);

    private static bool IsDealerBlackjack(BlackjackRound round) =>
        round.DealerCards.Count == 2 && round.DealerValue == 21;

    private static string FormatPayout(decimal payout) => payout == 1.5m ? "3:2" : "6:5";
}

public sealed record CardViewModel(string Rank, string Suit, bool IsRed);

public sealed record HandViewModel(
    IReadOnlyList<CardViewModel> Cards,
    int Total,
    decimal Wager,
    bool IsActive,
    bool IsBust,
    bool IsSurrendered);

public sealed record ResultHandViewModel(
    string Label,
    int Total,
    IReadOnlyList<CardViewModel> Cards,
    string Outcome);

public sealed record ComputerPlayerViewModel(
    string Name,
    IReadOnlyList<HandViewModel> Hands);
