namespace Geometry.Core;

public readonly record struct Vertex(int X, int Y);

public readonly record struct Triangle(Vertex A, Vertex B, Vertex Center)
{
    public static Triangle At(int index)
    {
        if (index is < 0 or >= Figure.Cells)
            throw new ArgumentOutOfRangeException(nameof(index));
        int square = index / 4;
        int x = (square % 2) * 2;
        int y = (square / 2) * 2;
        var tl = new Vertex(x, y);
        var tr = new Vertex(x + 2, y);
        var br = new Vertex(x + 2, y + 2);
        var bl = new Vertex(x, y + 2);
        var center = new Vertex(x + 1, y + 1);
        // Порядок секторов в квадрате: слева, сверху, справа, снизу.
        return (index % 4) switch
        {
            0 => new(bl, tl, center), 1 => new(tl, tr, center),
            2 => new(tr, br, center), _ => new(br, bl, center)
        };
    }
}
