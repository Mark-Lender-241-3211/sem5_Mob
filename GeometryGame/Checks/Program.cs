using Geometry.Core;

static void Check(bool success, string message)
{
    if (!success) throw new InvalidOperationException(message);
}

for (int i = 0; i <= ushort.MaxValue; i++)
{
    Figure original = new((ushort)i);
    Check(Figure.TryParse(original.Code, out var decoded) && decoded == original, "Код фигуры");
}
Check(!Figure.TryParse("0b_0112", out _) && !Figure.TryParse("111100001111000x", out _), "Некорректный код");
var a = FigureSet.Corner;
var centers = new HashSet<(int, int)>();
for (int i = 0; i < 16; i++)
{
    var t = Triangle.At(i);
    int sx = t.A.X + t.B.X + t.Center.X, sy = t.A.Y + t.B.Y + t.Center.Y;
    Check(centers.Add((sx, sy)), "Секторы совпадают");
    Check(a.IsFilled(i) == (sx + sy > 6 && (sx < 6 || sy < 6)), "Контур угла");
    Check(FigureSet.Diamond.IsFilled(i) == (Math.Abs(sx - 6) + Math.Abs(sy - 6) < 6), "Контур ромба");
}

var set = new FigureSet();
var generator = new ExerciseGenerator(set, new Random(15));
var first = generator.Next();
Check(first.Equation.Left == a && first.Equation.Right == FigureSet.Diamond &&
    first.Equation.Operation == Operation.Subtract && first.Answer.Mask == 0x0690, "Пример из методички");

// Независимый эталон: сравниваем по каждому треугольнику, не используя операторы Figure.
static bool Fits(Exercise task, Figure candidate)
{
    var eq = task.Equation;
    var left = task.Missing == MissingPart.Left ? candidate : eq.Left;
    var right = task.Missing == MissingPart.Right ? candidate : eq.Right;
    var result = task.Missing == MissingPart.Result ? candidate : eq.Result;
    for (int i = 0; i < 16; i++)
    {
        bool x = left.IsFilled(i), y = right.IsFilled(i);
        if (eq.Invert == Negation.Left) x = !x;
        if (eq.Invert == Negation.Right) y = !y;
        bool expected = eq.Operation switch
        {
            Operation.Add => x || y, Operation.Subtract => x && !y,
            Operation.And => x && y, Operation.Xor => x != y, Operation.Not => !x,
            _ => throw new InvalidOperationException()
        };
        if (result.IsFilled(i) != expected) return false;
    }
    return true;
}

var positions = new HashSet<int>();
var coverage = new HashSet<(Difficulty, Operation, Negation, MissingPart)>();
int total = 0;
foreach (var level in Enum.GetValues<Difficulty>())
foreach (bool unknown in new[] { false, true })
{
    Operation[] expected = level switch
    {
        Difficulty.Basic => [Operation.Add, Operation.Subtract],
        Difficulty.Logic => [Operation.Add, Operation.Subtract, Operation.And, Operation.Xor, Operation.Not],
        _ => [Operation.Add, Operation.Subtract, Operation.And, Operation.Xor]
    };
    Check(Levels.Allowed(level).SequenceEqual(expected), "Не те операции на уровне");
    for (int i = 0; i < 5000; i++)
    {
        Figure? custom = (i % 10) switch
        {
            0 => new(0), 1 => new(ushort.MaxValue), 2 => new(1),
            3 => new(0xFFFE), 4 => new(0x5D45), 5 => new(0x3FF6), _ => null
        };
        // Рисунок 0x3FF6 используем напрямую, без добавления в набор.
        if (custom.HasValue && custom.Value.Mask != 0x3FF6) set.Add(custom.Value);
        int countBeforePlay = set.Items.Count;
        Operation? selected = i < 2500 ? expected[i % expected.Length] : null;
        var task = generator.Next(level, unknown, selected, custom);
        Check(set.Items.Count == countBeforePlay, "Игра изменила набор");
        var eq = task.Equation;
        Check(expected.Contains(eq.Operation) && (selected == null || eq.Operation == selected), "Операция");
        Check((eq.Invert != Negation.None) == (level == Difficulty.Combined), "Комбинация с NOT");
        Check((task.Missing != MissingPart.Result) == unknown, "Режим поиска");
        Check(eq.Operation != Operation.Not || task.Missing != MissingPart.Right, "Унарный NOT");
        if (custom.HasValue) Check(eq.Left == custom.Value, "Фигура из редактора");
        coverage.Add((level, eq.Operation, eq.Invert, task.Missing));
        Check(task.Options.Count == 6 && task.Options.Distinct().Count() == 6, "Повтор вариантов");
        Check(task.Options.Count(f => Fits(task, f)) == 1, "Неоднозначный ответ");
        Check(task.Options.All(f => task.IsCorrect(f) == Fits(task, f)), "Ошибка проверки");
        int correct = task.Options.ToList().IndexOf(task.Answer);
        Check(correct >= 0 && task.IsCorrect(task.Answer), "Нет ответа");
        positions.Add(correct);
        int choice = i % 6;
        Check(!task.TrySelect(6) && task.TrySelect(choice) && !task.TrySelect(correct)
            && task.Selection == choice, "Блокировка повторной попытки");
        total++;
    }
}
// 2×3 базовых, 4×3 + 2 логических, 4×2×3 с инверсией.
Check(coverage.Count == 44 && positions.Count == 6, "Покрытие режимов");
Console.WriteLine($"OK: 65 536 кодов, {total} заданий, {coverage.Count} комбинации, всегда один ответ из шести.");
