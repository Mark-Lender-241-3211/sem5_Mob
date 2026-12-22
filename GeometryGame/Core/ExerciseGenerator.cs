namespace Geometry.Core;

public sealed class ExerciseGenerator(FigureSet set, Random random)
{
    private Equation? previous;
    private T Pick<T>(T[] items) => items[random.Next(items.Length)];

    public Exercise Next(Difficulty level = Difficulty.Basic, bool findUnknown = false,
                         Operation? chosen = null, Figure? custom = null)
    {
        var allowed = Levels.Allowed(level);
        if (chosen.HasValue && !allowed.Contains(chosen.Value))
            throw new ArgumentException("Операция недоступна на этом уровне.", nameof(chosen));

        Equation eq;
        if (previous == null && level == Difficulty.Basic && custom == null && chosen == null)
            eq = new(FigureSet.Corner, Operation.Subtract, FigureSet.Diamond);
        else
            eq = Generate(level, chosen ?? Pick(allowed), custom);

        previous = eq;
        var missing = findUnknown ? ChooseOperand(eq, custom.HasValue) : MissingPart.Result;
        return new Exercise(eq, missing, MakeOptions(eq, missing));
    }

    private Equation Generate(Difficulty level, Operation op, Figure? custom)
    {
        Figure[] items = set.Items.Where(f => f.Mask is not 0 and not ushort.MaxValue).ToArray();
        var left = custom ?? Pick(items);
        if (op == Operation.Not)
        {
            if (!custom.HasValue && previous?.Left == left)
                left = Pick(items.Where(f => f != left).ToArray());
            return new(left, op, default);
        }

        Negation invert = level != Difficulty.Combined ? Negation.None :
            random.Next(2) == 0 ? Negation.Left : Negation.Right;
        var candidates = items.Where(f => f != left && f != ~left).ToArray();
        // По возможности выбираем фигуры с общими и различающимися частями.
        var preferred = candidates.Where(f =>
            (left & f).Mask != 0 && (left - f).Mask != 0 && (f - left).Mask != 0
            && (left + f).Mask != ushort.MaxValue).ToArray();
        if (preferred.Length > 0)
            candidates = preferred;
        if (previous is Equation last && last.Left == left && candidates.Length > 1)
            candidates = candidates.Where(f => f != last.Right).ToArray();
        return new(left, op, Pick(candidates), invert);
    }

    private MissingPart ChooseOperand(Equation eq, bool hasCustom)
    {
        if (eq.Operation == Operation.Not)
            return MissingPart.Left;

        // Когда все варианты справа равносильны (например, пустая A в A − X),
        // скрываем левую фигуру. Правая всегда взята из непустых неполных фигур.
        bool rightMatters = !eq.Fits(MissingPart.Right, ~eq.Right);
        if (!rightMatters)
            return MissingPart.Left;
        return hasCustom || random.Next(2) == 0 ? MissingPart.Right : MissingPart.Left;
    }

    private Figure[] MakeOptions(Equation eq, MissingPart missing)
    {
        Figure answer = eq.Part(missing);
        var choices = new List<Figure> { answer };
        int[] positions = Enumerable.Range(0, Figure.Cells).ToArray();
        random.Shuffle(positions.AsSpan());
        void TryAdd(Figure candidate)
        {
            if (choices.Count < 6 && !choices.Contains(candidate) && !eq.Fits(missing, candidate))
                choices.Add(candidate);
        }

        // Типичная ошибка третьего уровня – забыть NOT.
        if (eq.Invert != Negation.None)
            TryAdd(missing == MissingPart.Result ? (eq with { Invert = Negation.None }).Result : ~answer);
        foreach (int i in positions)
        {
            TryAdd(answer.Toggle(i));
            if (choices.Count >= 4) break;
        }
        foreach (int i in positions)
        {
            foreach (int j in positions)
            {
                if (i != j) TryAdd(answer.Toggle(i).Toggle(j));
                if (choices.Count == 6) break;
            }
            if (choices.Count == 6) break;
        }
        if (choices.Count != 6)
            throw new InvalidOperationException("Не удалось подобрать разные варианты.");
        var result = choices.ToArray();
        random.Shuffle(result.AsSpan());
        return result;
    }
}
