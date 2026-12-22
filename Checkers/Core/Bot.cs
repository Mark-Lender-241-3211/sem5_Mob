namespace Checkers.Core;

public enum Difficulty { Easy, Normal, Hard }

public record Analysis(bool White, Step Step, int Depth, int Nodes, int Score);

public sealed class Bot(Difficulty level = Difficulty.Normal)
{
    private int nodes;
    private readonly (int Depth, int Budget) limits = level switch
    {
        Difficulty.Easy => (1, 2000),
        Difficulty.Normal => (4, 24000),
        Difficulty.Hard => (6, 100000),
        _ => throw new ArgumentOutOfRangeException(nameof(level))
    };

    // Углубляем поиск по одному ходу. Частично исследованный уровень
    // не влияет на решение: у всех вариантов должна быть одна глубина.
    public Analysis Choose(Position position, CancellationToken token = default)
    {
        if (position.Legal.Count == 0) throw new InvalidOperationException("Нет ходов");
        nodes = 0;
        var choices = position.Legal.ToArray();
        Random.Shared.Shuffle(choices.AsSpan());
        Analysis? completed = null;
        for (int depth = 1; depth <= limits.Depth; depth++)
        {
            int best = -100000;
            Step result = choices[0];
            foreach (var step in choices)
            {
                var next = position.Apply(step);
                int? score = Search(next, position.White, depth - (next.Forced < 0 ? 1 : 0), best, 100000, token);
                if (score == null)
                    return completed is null ? new(position.White, result, 0, nodes, Evaluate(position, position.White))
                                             : completed with { Nodes = nodes };
                if (score.Value > best) { best = score.Value; result = step; }
            }
            completed = new(position.White, result, depth, nodes, best);
        }
        return completed!;
    }

    private int? Search(Position p, bool us, int depth, int alpha, int beta, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (nodes >= limits.Budget) return null;
        nodes++;
        if (p.Legal.Count == 0) return p.White == us ? -50000 - depth : 50000 + depth;
        if (depth <= 0 && p.Forced < 0) return Evaluate(p, us);
        bool maximize = p.White == us;
        int best = maximize ? -100000 : 100000;
        foreach (var step in p.Legal)
        {
            var next = p.Apply(step);
            int? child = Search(next, us, depth - (next.Forced < 0 ? 1 : 0), alpha, beta, token);
            if (child is not int score) return null;
            if (maximize) { best = Math.Max(best, score); alpha = Math.Max(best, alpha); }
            else { best = Math.Min(best, score); beta = Math.Min(best, beta); }
            if (alpha >= beta) break;
        }
        return best;
    }

    private static int Evaluate(Position p, bool us)
    {
        int score = 0;
        for (int i = 0; i < 64; i++)
        {
            char piece = p.Board[i];
            if (piece == '.' || p.IsTaken(i)) continue;
            bool white = Position.IsWhite(piece);
            int value = char.IsUpper(piece) ? 320 : 100 + 4 * (white ? 7 - i / 8 : i / 8);
            score += us == white ? value : -value;
        }
        return score;
    }
}
