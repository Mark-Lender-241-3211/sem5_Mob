namespace Geometry.Core;

public sealed class FigureSet
{
    public static readonly Figure Corner = new(0b_0011_1111_1111_0000);
    public static readonly Figure Diamond = new(0b_0011_1001_0110_1100);
    private static readonly Figure[] builtIn =
    [
        Corner, Diamond,
        new(0b_0011_1111_1111_1100), new(0b_1111_1100_0110_0000),
        new(0b_0011_1001_1111_1111), new(0b_0000_0110_1001_0000),
        new(0b_1111_0000_0110_1100), new(0b_0011_1111_0110_1100),
        new(0b_0000_1111_1111_0000), new(0b_0011_1001_0110_0000),
        new(0b_0011_1001_0011_1001), new(0b_1100_0110_1001_0011)
    ];

    private readonly List<Figure> figures = new(builtIn);
    public IReadOnlyList<Figure> Items => figures.AsReadOnly();
    public IEnumerable<Figure> Custom => figures.Skip(builtIn.Length);
    public bool IsCustom(Figure figure) => figures.IndexOf(figure) >= builtIn.Length;
    public bool Remove(Figure figure) => IsCustom(figure) && figures.Remove(figure);
    public void Add(Figure figure)
    {
        if (!figures.Contains(figure))
            figures.Add(figure);
    }
}
