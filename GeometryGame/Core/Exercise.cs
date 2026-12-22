namespace Geometry.Core;

public enum Difficulty { Basic, Logic, Combined }
public enum Operation { Add, Subtract, And, Xor, Not }
public enum Negation { None, Left, Right }
public enum MissingPart { Left, Right, Result }

public static class Levels
{
    public static Operation[] Allowed(Difficulty level) => level switch
    {
        Difficulty.Basic => [Operation.Add, Operation.Subtract],
        Difficulty.Logic => [Operation.Add, Operation.Subtract, Operation.And, Operation.Xor, Operation.Not],
        Difficulty.Combined => [Operation.Add, Operation.Subtract, Operation.And, Operation.Xor],
        _ => throw new ArgumentOutOfRangeException(nameof(level))
    };
}

// Храним исходные фигуры. Инверсию применяем только при вычислении равенства.
public readonly record struct Equation(Figure Left, Operation Operation, Figure Right,
                                       Negation Invert = Negation.None)
{
    public Figure Result
    {
        get
        {
            Figure a = Invert == Negation.Left ? ~Left : Left;
            Figure b = Invert == Negation.Right ? ~Right : Right;
            return Operation switch
            {
                Operation.Add => a + b,
                Operation.Subtract => a - b,
                Operation.And => a & b,
                Operation.Xor => a ^ b,
                Operation.Not => ~a,
                _ => throw new ArgumentOutOfRangeException(nameof(Operation))
            };
        }
    }

    public Figure Part(MissingPart part) => part switch
    {
        MissingPart.Left => Left, MissingPart.Right => Right, _ => Result
    };

    // Сравниваем равенства после подстановки: разные маски могут дать один результат.
    public bool Fits(MissingPart part, Figure candidate) => part switch
    {
        MissingPart.Left => (this with { Left = candidate }).Result == Result,
        MissingPart.Right => (this with { Right = candidate }).Result == Result,
        _ => candidate == Result
    };
}

public sealed class Exercise(Equation equation, MissingPart missing, Figure[] options)
{
    public Equation Equation { get; } = equation;
    public MissingPart Missing { get; } = missing;
    public Figure Answer => Equation.Part(Missing);
    public IReadOnlyList<Figure> Options { get; } = Array.AsReadOnly(options);
    public int? Selection { get; private set; }

    public bool IsCorrect(Figure candidate) => Equation.Fits(Missing, candidate);

    public bool TrySelect(int index)
    {
        if (Selection is not null || index < 0 || index >= Options.Count)
            return false;
        Selection = index;
        return true;
    }
}
