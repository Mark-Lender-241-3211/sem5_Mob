using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Geometry.Core;

namespace GeometryGame;

public partial class MainWindow
{
    private static Point[] Corners(int index, double size)
    {
        var triangle = Triangle.At(index);
        Point ToScreen(Vertex v) => new(v.X * size / 4, v.Y * size / 4);
        return [ToScreen(triangle.A), ToScreen(triangle.B), ToScreen(triangle.Center)];
    }

    private static void Paint(Canvas board, Figure figure, Brush fill)
    {
        board.Children.Clear();
        board.Background = BrushOf("#F6F7FB");
        // Общая заливка без швов между треугольниками.
        var shape = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var context = shape.Open())
        {
            for (int i = 0; i < Figure.Cells; i++)
            {
                if (!figure.IsFilled(i)) continue;
                var p = Corners(i, board.Width);
                context.BeginFigure(p[0], true, true);
                context.LineTo(p[1], false, false);
                context.LineTo(p[2], false, false);
            }
        }
        shape.Freeze();
        board.Children.Add(new System.Windows.Shapes.Path
        {
            Data = shape, Fill = fill, Stretch = Stretch.None,
            Width = board.Width, Height = board.Height
        });
        if (figure.Mask == 0)
            board.Children.Add(new TextBlock
            {
                Text = "∅", FontSize = board.Width * 0.39, Foreground = fill,
                Width = board.Width, TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, board.Height * 0.21, 0, 0)
            });
    }
}
