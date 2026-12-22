namespace Checkers.Core;

public sealed class Game
{
    private readonly Dictionary<(string, bool), int> visits = new();
    private int quietKingTurns;
    private int stableTurns;
    private int threeKingsTurns;
    public Position Current { get; private set; }
    public string? Outcome { get; private set; }
    public Step? Last { get; private set; }
    public int Repetitions => visits.GetValueOrDefault((Current.Board, Current.White));
    public bool BothKings => Current.Board.Contains('W') && Current.Board.Contains('B');
    public bool? DrawOfferedByWhite { get; private set; }
    private bool offeredThisTurn;
    public bool CanOfferDraw => Outcome == null && Current.Forced < 0 && !offeredThisTurn
                                && (Repetitions >= 2 || BothKings);

    public bool OfferDraw(bool white)
    {
        if (!CanOfferDraw || white != Current.White) return false;
        DrawOfferedByWhite = white;
        offeredThisTurn = true;
        return true;
    }

    public bool ReplyDraw(bool white, bool accept)
    {
        if (Outcome != null || DrawOfferedByWhite is not bool sender || sender == white) return false;
        DrawOfferedByWhite = null;
        if (accept) Outcome = "Ничья · по соглашению игроков";
        return true;
    }

    public Game(Position? initial = null)
    {
        Current = initial ?? new();
        visits[(Current.Board, Current.White)] = 1;
        CheckWin();
    }

    public bool TryMove(int from, int to)
    {
        if (Outcome != null) return false;
        var before = Current;
        foreach (var step in before.Legal)
        {
            if (step.From != from || step.To != to) continue;
            Last = step;
            DrawOfferedByWhite = null;
            offeredThisTurn = false;
            Current = before.Apply(step);
            if (Current.Forced < 0)
            {
                CheckWin();
                if (Outcome == null) CheckDraw(before, step);
            }
            return true;
        }
        return false;
    }

    public void Resign(bool white)
    {
        DrawOfferedByWhite = null;
        Outcome ??= white ? "Победили чёрные · белые сдались" : "Победили белые · чёрные сдались";
    }

    private void CheckWin()
    {
        if (Current.Legal.Count == 0)
            Outcome = Current.White ? "Победили чёрные" : "Победили белые";
    }

    private void CheckDraw(Position before, Step step)
    {
        string b = Current.Board;
        bool capture = step.Taken >= 0;
        bool promotion = char.IsLower(before.Board[step.From]) && char.IsUpper(b[step.To]);
        if (capture || promotion) visits.Clear();
        var key = (b, Current.White);
        visits[key] = visits.GetValueOrDefault(key) + 1;
        if (visits[key] >= 3)
        {
            Outcome = "Ничья · троекратное повторение позиции";
            return;
        }

        int count = b.Count(p => p != '.');
        stableTurns = BothKings && !capture && !promotion ? stableTurns + 1 : 0;
        quietKingTurns = !capture && char.IsUpper(before.Board[step.From]) ? quietKingTurns + 1 : 0;
        int white = b.Count(Position.IsWhite);
        int black = count - white;
        bool threeAgainstOne = (black == 1 && b.Contains('B') && b.Count(p => p == 'W') >= 3)
                           || (white == 1 && b.Contains('W') && b.Count(p => p == 'B') >= 3);
        threeKingsTurns = threeAgainstOne && !capture && !promotion ? threeKingsTurns + 1 : 0;
        if (threeKingsTurns >= 30 || (count <= 3 && stableTurns >= 10)
            || (count is 4 or 5 && (stableTurns >= 60 || quietKingTurns >= 30))
            || (count is 6 or 7 && (stableTurns >= 120 || quietKingTurns >= 50)))
            Outcome = "Ничья · затяжное окончание";
    }
}
