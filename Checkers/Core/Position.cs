namespace Checkers.Core;

// Индексы от a8 (0) до h1 (63). w/b – простые, W/B – дамки.
public readonly record struct Step(int From, int To, int Taken = -1);

public sealed class Position
{
    private static readonly (int dy, int dx)[] Directions = [(-1,-1), (-1,1), (1,-1), (1,1)];
    public const string Initial =
        ".b.b.b.b" + "b.b.b.b." + ".b.b.b.b" + "........" +
        "........" + "w.w.w.w." + ".w.w.w.w" + "w.w.w.w.";

    public string Board { get; }
    public bool White { get; }
    public int Forced { get; }
    public ulong Captured { get; }
    public IReadOnlyList<Step> Legal { get; }
    public bool MustCapture => Legal.Count > 0 && Legal[0].Taken >= 0;
    public bool IsTaken(int square) => (Captured & (1UL << square)) != 0;
    public static bool IsWhite(char piece) => piece is 'w' or 'W';

    public Position(string board = Initial, bool white = true) : this(board, white, -1, 0) { }

    private Position(string board, bool white, int forced, ulong captured)
    {
        Board = board;
        White = white;
        Forced = forced;
        Captured = captured;
        Legal = Generate().AsReadOnly();
    }

    private List<Step> Generate()
    {
        var jumps = new List<Step>();
        var moves = new List<Step>();
        for (int from = 0; from < 64; from++)
        {
            if (Forced >= 0 && from != Forced) continue;
            char piece = Board[from];
            if (piece == '.' || IsWhite(piece) != White || IsTaken(from)) continue;
            bool king = char.IsUpper(piece);
            foreach (var (dy,dx) in Directions)
            {
                int victim = -1;
                for (int n = 1; n <= (king ? 7 : 2); n++)
                {
                    int y = from / 8 + n * dy, x = from % 8 + n * dx;
                    if (y is < 0 or > 7 || x is < 0 or > 7) break;
                    int to = y * 8 + x;
                    char target = Board[to];
                    if (target != '.')
                    {
                        // Побитые фигуры остаются препятствиями до конца серии.
                        if (victim >= 0 || IsTaken(to) || IsWhite(target) == White) break;
                        victim = to;
                        continue;
                    }
                    if (victim >= 0) jumps.Add(new(from, to, victim));
                    else
                    {
                        if (Forced < 0 && (king || dy == (White ? -1 : 1)))
                            moves.Add(new(from, to));
                        if (!king) break;
                    }
                }
            }
        }
        return jumps.Count > 0 ? jumps : moves;
    }

    // Вызывается только для шага из Legal. За один запрос выполняется один прыжок.
    internal Position Apply(Step step)
    {
        char[] board = Board.ToCharArray();
        char piece = board[step.From];
        board[step.From] = '.';
        if (step.To / 8 == (White ? 0 : 7)) piece = char.ToUpperInvariant(piece);
        board[step.To] = piece;
        if (step.Taken >= 0)
        {
            ulong captured = Captured | (1UL << step.Taken);
            var next = new Position(new string(board), White, step.To, captured);
            if (next.Legal.Count > 0) return next;
            for (int i = 0; i < 64; i++)
                if (next.IsTaken(i)) board[i] = '.';
        }
        return new Position(new string(board), !White);
    }
}
