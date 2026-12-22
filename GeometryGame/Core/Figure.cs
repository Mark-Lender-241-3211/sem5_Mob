namespace Geometry.Core;

// Бит 15 задаёт треугольник № 1, бит 0 – треугольник № 16.
public readonly record struct Figure(ushort Mask)
{
    public const int Cells = 16;

    private static int Bit(int index)
    {
        if (index is < 0 or >= Cells)
            throw new ArgumentOutOfRangeException(nameof(index));
        return 1 << (Cells - 1 - index);
    }

    public bool IsFilled(int index) => (Mask & Bit(index)) != 0;
    public Figure Toggle(int index) => new((ushort)(Mask ^ Bit(index)));

    public static Figure operator +(Figure a, Figure b) => new((ushort)(a.Mask | b.Mask));
    public static Figure operator -(Figure a, Figure b) => new((ushort)(a.Mask & ~b.Mask));
    public static Figure operator &(Figure a, Figure b) => new((ushort)(a.Mask & b.Mask));
    public static Figure operator ^(Figure a, Figure b) => new((ushort)(a.Mask ^ b.Mask));
    public static Figure operator ~(Figure a) => new((ushort)(a.Mask ^ ushort.MaxValue));

    public string Code
    {
        get
        {
            string bits = Convert.ToString(Mask, 2).PadLeft(Cells, '0');
            return $"0b_{bits[..4]}_{bits[4..8]}_{bits[8..12]}_{bits[12..]}";
        }
    }

    public static bool TryParse(string code, out Figure figure)
    {
        figure = default;
        string bits = code.Trim();
        if (bits.StartsWith("0b", StringComparison.OrdinalIgnoreCase))
            bits = bits[2..];
        bits = bits.Replace("_", "").Replace(" ", "");
        if (bits.Length != Cells || bits.Any(c => c != '0' && c != '1'))
            return false;
        figure = new Figure(Convert.ToUInt16(bits, 2));
        return true;
    }
}
