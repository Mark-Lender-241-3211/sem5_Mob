using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Geometry.Core;

namespace GeometryGame;

public partial class MainWindow
{
    private readonly FigureStorage storage = new(FindFiguresFile());

    private static string FindFiguresFile()
    {
        // Запуск из VS Code, терминала или напрямую из bin.
        for (var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
             dir != null; dir = dir.Parent)
        {
            if (System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "GeometryGame.csproj")))
                return System.IO.Path.Combine(dir.FullName, "figures.json");
        }
        // Если перенесли только готовую программу, сохраняем рядом с ней.
        return System.IO.Path.Combine(AppContext.BaseDirectory, "figures.json");
    }
    private bool storageAvailable = true;

    private void LoadFigures()
    {
        try { storage.Load(set); }
        catch (System.Text.Json.JsonException)
        {
            MessageBox.Show("Файл фигур повреждён и сохранён с расширением .bak. Загружены стандартные фигуры.", "Геометрия");
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            storageAvailable = false;
            MessageBox.Show("Не удалось открыть figures.json. Чтобы не потерять данные, сохранение отключено до перезапуска.", "Геометрия");
        }
    }

    private bool SaveFigures(IEnumerable<Figure> figures)
    {
        if (storageAvailable)
        {
            try { storage.Save(figures); return true; }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
        }
        EditorNote.Foreground = Red;
        EditorNote.Text = "Не удалось записать figures.json. Набор не изменён.";
        return false;
    }

    private void RemoveFromSet(object sender, RoutedEventArgs e)
    {
        if (!set.IsCustom(drawing)) return;
        if (!SaveFigures(set.Custom.Where(f => f != drawing))) return;
        set.Remove(drawing);
        ShowGallery();
        EditorNote.Foreground = Green;
        EditorNote.Text = "Фигура удалена. Чтобы вернуть её, нажми «Добавить в набор».";
    }

    private void DrawEditor()
    {
        CanvasBoard.Children.Clear();
        int count = 0;
        for (int i = 0; i < Figure.Cells; i++)
        {
            int index = i;
            bool filled = drawing.IsFilled(i);
            if (filled) count++;
            Point[] points = Corners(index, CanvasBoard.Width);
            var sector = new Polygon
            {
                Points = new PointCollection(points),
                Fill = filled ? Orange : Brushes.White,
                Stroke = BrushOf("#343C54"), StrokeThickness = 1.15,
                Cursor = Cursors.Hand, ToolTip = $"Треугольник № {index + 1}  ·  Бит {(filled ? 1 : 0)}"
            };
            sector.MouseEnter += (_, _) => sector.Fill = filled ? BrushOf("#C34208") : BrushOf("#FFE3CF");
            sector.MouseLeave += (_, _) => sector.Fill = filled ? Orange : Brushes.White;
            sector.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                drawing = drawing.Toggle(index);
                DrawEditor();
            };
            CanvasBoard.Children.Add(sector);
            var label = new TextBlock
            {
                Text = (index + 1).ToString(), Foreground = filled ? Brushes.White : Grey,
                FontSize = 18, FontWeight = FontWeights.SemiBold,
                Width = 36, TextAlignment = TextAlignment.Center, IsHitTestVisible = false
            };
            Canvas.SetLeft(label, points.Average(p => p.X) - 18);
            Canvas.SetTop(label, points.Average(p => p.Y) - 12);
            CanvasBoard.Children.Add(label);
        }
        FilledCount.Text = $"Закрашено: {count} из {Figure.Cells}";
        Code.Text = drawing.Code;
        RemoveButton.IsEnabled = set.IsCustom(drawing);
        EditorNote.Text = "Выбери фигуру из набора или создай свою.";
        EditorNote.Foreground = Grey;
    }

    private void ShowGallery()
    {
        Gallery.Children.Clear();
        RemoveButton.IsEnabled = set.IsCustom(drawing);
        CollectionTitle.Text = $"Набор фигур  ·  {set.Items.Count}";
        foreach (var figure in set.Items)
        {
            var thumbnail = new Canvas { Width = 36, Height = 36 };
            Paint(thumbnail, figure, Orange);
            var button = new Button
            {
                Content = thumbnail, ToolTip = figure.Code,
                Padding = new Thickness(5), Margin = new Thickness(0, 0, 6, 4)
            };
            button.Click += (_, _) => { drawing = figure; DrawEditor(); };
            Gallery.Children.Add(button);
        }
    }

    private void ClearFigure(object sender, RoutedEventArgs e)
    {
        drawing = default;
        DrawEditor();
    }

    private bool ReadCode()
    {
        if (!Figure.TryParse(Code.Text, out Figure parsed))
        {
            EditorNote.Text = "Нужно 16 нулей и единиц. Пример: 0b_0011_1111_1111_0000";
            EditorNote.Foreground = Red;
            Code.Focus();
            return false;
        }
        drawing = parsed;
        DrawEditor();
        return true;
    }

    private void ApplyCode(object sender, RoutedEventArgs e)
    {
        if (ReadCode())
        {
            EditorNote.Foreground = Green;
            EditorNote.Text = "Код применён.";
        }
    }

    private void CopyCode(object sender, RoutedEventArgs e)
    {
        if (!ReadCode()) return;
        try
        {
            Clipboard.SetText(drawing.Code);
            EditorNote.Text = "Код скопирован.";
            EditorNote.Foreground = Green;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Code.SelectAll();
            Code.Focus();
            EditorNote.Text = "Буфер обмена занят. Попробуй Ctrl+C.";
            EditorNote.Foreground = Red;
        }
    }

    private void AddToSet(object sender, RoutedEventArgs e)
    {
        if (!ReadCode()) return;
        if (set.Items.Contains(drawing))
        {
            EditorNote.Text = "Такая фигура уже есть в наборе.";
            return;
        }
        if (!SaveFigures(set.Custom.Append(drawing))) return;
        set.Add(drawing);
        ShowGallery();
        GalleryScroller.ScrollToEnd();
        EditorNote.Foreground = Green;
        EditorNote.Text = "Фигура добавлена в набор.";
    }

    private void PlayCustom(object sender, RoutedEventArgs e)
    {
        if (ReadCode()) StartExercise(drawing);
    }
}
