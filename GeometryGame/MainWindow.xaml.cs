using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Geometry.Core;

namespace GeometryGame;

public partial class MainWindow : Window
{
    private readonly FigureSet set = new();
    private readonly ExerciseGenerator generator;
    private Exercise current = null!;
    private Figure drawing = FigureSet.Corner;
    private int solved, attempted;
    private Difficulty Level => (Difficulty)LevelPicker.SelectedIndex;
    private Operation[] available = [];
    private IInputElement? focusBeforeHelp;

    private static readonly Brush Purple = BrushOf("#5948D9");
    private static readonly Brush Green = BrushOf("#087863");
    private static readonly Brush Red = BrushOf("#B82F4E");
    private static readonly Brush Grey = BrushOf("#556480");
    private static readonly Brush Orange = BrushOf("#E3520B");
    private static Brush BrushOf(string value) =>
        new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));

    public MainWindow()
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width * 0.96);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height * 0.96);
        LoadFigures();
        generator = new ExerciseGenerator(set, Random.Shared);
        Page.SizeChanged += (_, e) => { if (e.WidthChanged) ResizeLayout(); };
        Scroller.SizeChanged += (_, _) => ResizeLayout();
        LevelPicker.SelectionChanged += (_, _) => UpdateOperations();
        FindUnknown.Click += (_, _) => StartExercise();
        DrawEditor();
        ShowGallery();
        UpdateOperations();
    }

    private void ResizeLayout()
    {
        double width = Page.ActualWidth;
        // Шрифт и кнопки не масштабируем с окном. Меняем сетку и размеры рисунков.
        Answers.Columns = width >= 792 ? 6 : 3;
        // На небольших экранах учитываем и высоту, особенно при 125–150% DPI.
        // Оставляем место для панели управления, условия и текста под ответами.
        var space = Math.Max(0, Scroller.ActualHeight - 380);
        EquationBox.MaxHeight = Math.Clamp(Math.Min(width * 0.17, space * 0.56), 92, 195);
        foreach (Button button in Answers.Children)
            if (button.Content is StackPanel panel && panel.Children[0] is Viewbox preview)
                preview.MaxHeight = AnswerHeight();
        bool narrow = width < 750;
        SecondColumn.Width = narrow ? new GridLength(0) : new GridLength(1.15, GridUnitType.Star);
        Grid.SetRow(CodeCard, narrow ? 1 : 0);
        Grid.SetColumn(CodeCard, narrow ? 0 : 1);
        DrawingCard.Margin = narrow ? new Thickness(0,0,0,12) : new Thickness(0,0,12,0);
    }

    private double AnswerHeight()
    {
        int rows = Answers.Columns == 6 ? 1 : 2;
        return Math.Clamp((Scroller.ActualHeight - 380) * 0.44 / rows, 72, 152);
    }

    private void UpdateOperations()
    {
        OperationPicker.SelectionChanged -= PickOperation;
        available = Levels.Allowed(Level);
        OperationPicker.Items.Clear();
        OperationPicker.Items.Add("Все на этом уровне");
        foreach (var op in available)
        {
            string label = op switch
            {
                Operation.Add => "+   Сложение",
                Operation.Subtract => "−   Вычитание",
                Operation.And => "AND   Пересечение",
                Operation.Xor => "XOR   Различия",
                _ => "NOT   Инверсия"
            };
            OperationPicker.Items.Add(Level == Difficulty.Combined ? "NOT и " + Symbol(op) : label);
        }
        OperationPicker.SelectedIndex = 0;
        OperationPicker.SelectionChanged += PickOperation;
        StartExercise();
    }

    private void PickOperation(object sender, SelectionChangedEventArgs e) => StartExercise();

    private void SelectPage(bool play)
    {
        PlayPage.Visibility = play ? Visibility.Visible : Visibility.Collapsed;
        EditPage.Visibility = play ? Visibility.Collapsed : Visibility.Visible;
        PlayTab.Background = play ? Purple : Brushes.White;
        EditTab.Background = play ? Brushes.White : Purple;
        PlayTab.Foreground = play ? Brushes.White : Grey;
        EditTab.Foreground = play ? Grey : Brushes.White;
        Scroller.ScrollToTop();
    }

    private void OpenPlay(object sender, RoutedEventArgs e) => SelectPage(true);
    private void OpenEditor(object sender, RoutedEventArgs e) => SelectPage(false);

    private void StartExercise(Figure? first = null)
    {
        int index = OperationPicker.SelectedIndex;
        Operation? selected = index > 0 ? available[index - 1] : null;
        current = generator.Next(Level, FindUnknown.IsChecked == true, selected, first);
        SelectPage(true);
        Prompt.Text = current.Missing == MissingPart.Result ? "Выбери результат" : "Какая фигура пропущена?";
        DrawEquation();
        RenderChoices();
        UpdateScore();
        Feedback.Text = "Выбери один из шести вариантов мышью или клавишами 1–6.";
        Feedback.Foreground = Grey;
        Next.IsEnabled = false;
    }

    private static string Symbol(Operation op) => op switch
    {
        Operation.Add => "+", Operation.Subtract => "−", Operation.And => "AND",
        Operation.Xor => "XOR", _ => "NOT"
    };

    private void DrawEquation()
    {
        var eq = current.Equation;
        Sign.Text = Symbol(eq.Operation);
        Sign.FontSize = Sign.Text.Length == 1 ? 40 : 27;
        Rule.Text = eq.Operation switch
        {
            Operation.Add => "Сложение: объедини закрашенные части.",
            Operation.Subtract => "Вычитание: убери из левой фигуры закрашенные части правой.",
            Operation.And => "AND: оставь только общие закрашенные части.",
            Operation.Xor => "XOR: оставь части, закрашенные ровно в одной фигуре.",
            _ => "NOT: поменяй местами закрашенные и пустые треугольники."
        };
        if (eq.Invert != Negation.None)
            Rule.Text = "Сначала инвертируй фигуру после NOT. " + Rule.Text;
        bool unary = eq.Operation == Operation.Not;
        LeftGroup.Visibility = unary ? Visibility.Collapsed : Visibility.Visible;
        NotLeft.Visibility = eq.Invert == Negation.Left ? Visibility.Visible : Visibility.Collapsed;
        NotRight.Visibility = eq.Invert == Negation.Right ? Visibility.Visible : Visibility.Collapsed;
        if (!unary) DrawPart(LeftBoard, MissingPart.Left);
        DrawPart(RightBoard, unary ? MissingPart.Left : MissingPart.Right);
        DrawPart(ResultBoard, MissingPart.Result);
    }

    private void DrawPart(Canvas board, MissingPart part)
    {
        bool missing = part == current.Missing;
        if (!missing || current.Selection.HasValue)
        {
            Paint(board, current.Equation.Part(part), missing ? Green : Orange);
            return;
        }
        board.Children.Clear();
        board.Background = Brushes.Transparent;
        board.Children.Add(new Border
        {
            Width = board.Width, Height = board.Height, CornerRadius = new CornerRadius(14),
            Background = BrushOf("#F4F2FF"), BorderBrush = BrushOf("#DCD5FF"),
            BorderThickness = new Thickness(2),
            Child = new TextBlock
            {
                Text = "?", FontSize = 52, Foreground = Purple, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        });
    }

    private void RenderChoices()
    {
        Answers.Children.Clear();
        for (int i = 0; i < current.Options.Count; i++)
        {
            int index = i;
            Figure option = current.Options[i];
            bool correct = current.Selection != null && current.IsCorrect(option);
            bool wrong = current.Selection == i && !correct;
            Brush color = correct ? Green : wrong ? Red : Orange;
            var board = new Canvas { Width = 112, Height = 112 };
            Paint(board, option, color);
            var content = new StackPanel();
            content.Children.Add(new Viewbox { Child = board, MaxHeight = AnswerHeight(), Stretch = Stretch.Uniform });
            content.Children.Add(new TextBlock
            {
                Text = $"{i + 1}" + (correct ? " · Верно" : wrong ? " · Ошибка" : ""),
                Foreground = correct || wrong ? color : Grey, FontSize = 14,
                TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 7, 0, 0)
            });
            var button = new Button
            {
                Content = content, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(4), Padding = new Thickness(10),
                BorderThickness = new Thickness(2),
                BorderBrush = correct || wrong ? color : BrushOf("#DFE4F0"),
                Background = correct ? BrushOf("#E8FBF2") : wrong ? BrushOf("#FFF1F2") : Brushes.White,
                IsHitTestVisible = current.Selection == null, Focusable = current.Selection == null
            };
            button.Click += (_, _) => Choose(index);
            Answers.Children.Add(button);
        }
    }

    private void Choose(int index)
    {
        if (!current.TrySelect(index)) return;
        attempted++;
        bool correct = current.IsCorrect(current.Options[index]);
        if (correct) solved++;
        UpdateScore();
        DrawEquation();
        RenderChoices();
        int number = current.Options.ToList().IndexOf(current.Answer) + 1;
        Feedback.Text = correct ? "Верно! Нажми Enter для следующего задания."
                                : $"Верный вариант – {number}. Он показан зелёным в выражении.";
        Feedback.Foreground = correct ? Green : Red;
        Next.IsEnabled = true;
        Next.Focus();
    }

    private void UpdateScore() => Score.Text = $"Правильно: {solved} из {attempted}";
    private void NextExercise(object sender, RoutedEventArgs e)
    {
        if (current.Selection.HasValue) StartExercise();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1)
        {
            e.Handled = true;
            if (e.IsRepeat) return;
            if (HelpOverlay.IsVisible) HideHelp();
            else ShowHelp(sender, e);
            return;
        }
        if (HelpOverlay.IsVisible)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                HideHelp();
            }
            return;
        }
        if (!PlayPage.IsVisible || Keyboard.Modifiers != ModifierKeys.None ||
            OperationPicker.IsDropDownOpen || LevelPicker.IsDropDownOpen) return;

        int digit = e.Key switch
        {
            Key.D1 or Key.NumPad1 => 1, Key.D2 or Key.NumPad2 => 2,
            Key.D3 or Key.NumPad3 => 3, Key.D4 or Key.NumPad4 => 4,
            Key.D5 or Key.NumPad5 => 5, Key.D6 or Key.NumPad6 => 6, _ => 0
        };
        if (digit > 0)
        {
            e.Handled = true;
            Choose(digit - 1);
        }
        else if (e.Key == Key.Enter && current.Selection.HasValue)
        {
            e.Handled = true;
            if (!e.IsRepeat) StartExercise();
        }
    }

    private void ShowHelp(object sender, RoutedEventArgs e)
    {
        OperationPicker.IsDropDownOpen = LevelPicker.IsDropDownOpen = false;
        focusBeforeHelp = Keyboard.FocusedElement;
        if (OperationExamples.Children.Count == 0)
        {
            AddExample(Operation.Add, "Объедини все закрашенные части.");
            AddExample(Operation.Subtract, "Убери из левой фигуры части, закрашенные справа.");
            AddExample(Operation.And, "Оставь только общие закрашенные части.");
            AddExample(Operation.Xor, "Оставь части, закрашенные ровно в одной фигуре.");
            AddExample(Operation.Not, "Поменяй местами пустые и закрашенные части.");
        }
        HelpOverlay.Visibility = Visibility.Visible;
        HelpScroll.ScrollToTop();
        CloseHelpButton.Focus();
    }

    private void HideHelp()
    {
        HelpOverlay.Visibility = Visibility.Collapsed;
        Keyboard.Focus(focusBeforeHelp);
        focusBeforeHelp = null;
    }

    private void CloseHelp(object sender, RoutedEventArgs e) => HideHelp();

    private void DismissHelp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        HideHelp();
    }

    private void AddExample(Operation operation, string description)
    {
        var eq = new Equation(FigureSet.Corner, operation, FigureSet.Diamond);
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
        var formula = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
        void Draw(Figure figure, Brush color)
        {
            var board = new Canvas { Width = 32, Height = 32 };
            Paint(board, figure, color);
            formula.Children.Add(board);
        }
        void Label(string text, int width) => formula.Children.Add(new TextBlock
        {
            Text = text, Width = width, Foreground = Purple, FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center
        });

        if (operation == Operation.Not)
            formula.Children.Add(new Border { Width = 32 });
        else
            Draw(eq.Left, Orange);
        Label(Symbol(operation), 48);
        Draw(operation == Operation.Not ? eq.Left : eq.Right, Orange);
        Label("=", 26);
        Draw(eq.Result, Green);
        row.Children.Add(formula);
        row.Children.Add(new TextBlock
        {
            Text = description, TextWrapping = TextWrapping.Wrap, Foreground = Grey,
            VerticalAlignment = VerticalAlignment.Center
        });
        OperationExamples.Children.Add(row);
    }
}
