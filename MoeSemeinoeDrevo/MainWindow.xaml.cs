using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using MoeSemeinoeDrevo.Data;
using MoeSemeinoeDrevo.Models;

namespace MoeSemeinoeDrevo;

public partial class MainWindow : Window
{
    private readonly FamilyRepository repo = new();
    private bool dark;
    private FamilyTree? Selected => TreesList.SelectedItem as FamilyTree;

    public MainWindow()
    {
        InitializeComponent();
        TreesList.ItemsSource = repo.GetTrees();
        if (TreesList.Items.Count > 0) TreesList.SelectedIndex = 0;
    }

    private void TreesList_SelectionChanged(object s, SelectionChangedEventArgs e)
    {
        if (Selected is null) return;
        SelectedTreeTitle.Text = Selected.Name;
        PeopleGrid.ItemsSource = repo.GetPeople(Selected.Id);
    }

    private void AddTree_Click(object s, RoutedEventArgs e)
    {
        var w = new TextEntryWindow("Название дерева") { Owner = this };
        if (w.ShowDialog() != true || string.IsNullOrWhiteSpace(w.Value)) return;
        repo.AddTree(w.Value.Trim());
        TreesList.ItemsSource = repo.GetTrees();
        TreesList.SelectedIndex = TreesList.Items.Count - 1;
    }

    private void AddPerson_Click(object s, RoutedEventArgs e)
    {
        if (Selected is null) return;
        var w = new TextEntryWindow("ФИО родственника") { Owner = this };
        if (w.ShowDialog() != true || string.IsNullOrWhiteSpace(w.Value)) return;
        repo.AddPerson(Selected.Id, w.Value.Trim());
        PeopleGrid.ItemsSource = repo.GetPeople(Selected.Id);
    }

    private void Merge_Click(object s, RoutedEventArgs e) => new MergeWindow(repo.GetTrees()) { Owner = this }.ShowDialog();

    private void Theme_Click(object s, RoutedEventArgs e)
    {
        dark = !dark;
        var d = Application.Current.Resources;
        d["WindowBrush"] = BrushFrom(dark ? "#FF20242B" : "#FFF7F4EC");
        d["PanelBrush"] = BrushFrom(dark ? "#FF2C323C" : "#FFFFFFFF");
        d["TextBrush"] = BrushFrom(dark ? "#FFF2F2F2" : "#FF242424");
    }

    private static SolidColorBrush BrushFrom(string value) =>
        (SolidColorBrush)new BrushConverter().ConvertFromString(value)!;

    private void ShowTree_Click(object s, RoutedEventArgs e)
    {
        var people = repo.GetAllPeople();
        var relationships = repo.GetRelationships();
        var trees = repo.GetTrees();
        if (people.Count == 0)
        {
            MessageBox.Show("В базе пока нет родственников.", "Семейное древо");
            return;
        }

        const double columnWidth = 330;
        const double cardWidth = 285;
        const double cardHeight = 126;
        const double rowGap = 24;
        const double top = 92;

        var groups = people.GroupBy(p => p.TreeId).OrderBy(g => g.Key).ToList();
        var maxRows = groups.Max(g => g.Count());
        var canvas = new Canvas
        {
            Width = Math.Max(360, groups.Count * columnWidth),
            Height = top + maxRows * (cardHeight + rowGap) + 40,
            Background = new SolidColorBrush(Color.FromRgb(245, 242, 233))
        };
        var centers = new Dictionary<long, Point>();

        for (int col = 0; col < groups.Count; col++)
        {
            var group = groups[col].ToList();
            var treeName = trees.FirstOrDefault(t => t.Id == group[0].TreeId)?.Name ?? "Ветвь рода";
            var heading = new TextBlock
            {
                Text = treeName,
                FontSize = 19,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(25, 48, 76))
            };
            Canvas.SetLeft(heading, col * columnWidth + 12);
            Canvas.SetTop(heading, 28);
            canvas.Children.Add(heading);

            for (int row = 0; row < group.Count; row++)
            {
                var person = group[row];
                var x = col * columnWidth + 12;
                var y = top + row * (cardHeight + rowGap);
                centers[person.Id] = new Point(x + cardWidth / 2, y + cardHeight / 2);
            }
        }

        foreach (var rel in relationships)
        {
            if (!centers.TryGetValue(rel.PersonId, out var a) || !centers.TryGetValue(rel.RelatedPersonId, out var b)) continue;
            var line = new Line
            {
                X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y,
                Stroke = rel.RelationType == "родитель"
                    ? new SolidColorBrush(Color.FromRgb(54, 112, 88))
                    : rel.RelationType == "супруги"
                        ? new SolidColorBrush(Color.FromRgb(166, 78, 65))
                        : new SolidColorBrush(Color.FromRgb(92, 112, 142)),
                StrokeThickness = 2.5,
                Opacity = 0.75
            };
            canvas.Children.Add(line);
            var label = new TextBlock
            {
                Text = rel.RelationType,
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromRgb(70, 70, 70)),
                Background = Brushes.White
            };
            Canvas.SetLeft(label, (a.X + b.X) / 2 - 28);
            Canvas.SetTop(label, (a.Y + b.Y) / 2 - 10);
            canvas.Children.Add(label);
        }

        for (int col = 0; col < groups.Count; col++)
        {
            var group = groups[col].ToList();
            for (int row = 0; row < group.Count; row++)
            {
                var person = group[row];
                var x = col * columnWidth + 12;
                var y = top + row * (cardHeight + rowGap);
                var panel = new Border
                {
                    Width = cardWidth,
                    Height = cardHeight,
                    Padding = new Thickness(10),
                    CornerRadius = new CornerRadius(10),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(194, 174, 128)),
                    BorderThickness = new Thickness(1.3),
                    Background = Brushes.White,
                    Effect = new System.Windows.Media.Effects.DropShadowEffect
                    {
                        BlurRadius = 7, ShadowDepth = 2, Opacity = 0.15
                    },
                    Child = new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = person.FullName, FontWeight = FontWeights.Bold, FontSize = 14, TextWrapping = TextWrapping.Wrap },
                            new TextBlock { Text = "Рождение: " + (person.BirthDate ?? "неизвестно") + (string.IsNullOrWhiteSpace(person.BirthPlace) ? "" : " · " + person.BirthPlace), FontSize = 10, Margin = new Thickness(0,4,0,0), TextWrapping = TextWrapping.Wrap },
                            new TextBlock { Text = string.IsNullOrWhiteSpace(person.Notes) ? "" : person.Notes, FontSize = 10, Foreground = Brushes.DimGray, TextWrapping = TextWrapping.Wrap, MaxHeight = 43, Margin = new Thickness(0,3,0,0) }
                        }
                    }
                };
                Canvas.SetLeft(panel, x);
                Canvas.SetTop(panel, y);
                canvas.Children.Add(panel);
            }
        }

        var legend = new TextBlock
        {
            Text = "Зелёная линия — родитель · красная — супруги · синяя — брат/сестра. Связи, отмеченные как семейные сведения, требуют документальной проверки.",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(55, 55, 55)),
            TextWrapping = TextWrapping.Wrap,
            Width = 950
        };
        Canvas.SetLeft(legend, 12);
        Canvas.SetTop(legend, 4);
        canvas.Children.Add(legend);

        var window = new Window
        {
            Title = "Графическое семейное древо",
            Width = 1050,
            Height = 760,
            MinWidth = 700,
            MinHeight = 500,
            Owner = this,
            Background = new SolidColorBrush(Color.FromRgb(245, 242, 233)),
            Content = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = canvas
            }
        };
        window.ShowDialog();
    }

    private void ShowCoat_Click(object s, RoutedEventArgs e)
    {
        var gold = new SolidColorBrush(Color.FromRgb(220, 180, 78));
        var blue = new SolidColorBrush(Color.FromRgb(17, 42, 73));
        var red = new SolidColorBrush(Color.FromRgb(155, 49, 47));
        var canvas = new Canvas { Width = 620, Height = 760, Background = new SolidColorBrush(Color.FromRgb(248, 246, 239)) };

        AddLabel(canvas, "ГЕРБ РОДА СИНЮШКИНЫХ", 40, 18, 540, 28, 22, blue, true, TextAlignment.Center);

        var crown = new Polygon
        {
            Points = new PointCollection { new(230,105), new(250,65), new(280,92), new(310,55), new(340,92), new(370,65), new(390,105) },
            Fill = gold, Stroke = blue, StrokeThickness = 3
        };
        canvas.Children.Add(crown);
        AddCircle(canvas, 273, 82, 9, red);
        AddCircle(canvas, 303, 72, 9, red);
        AddCircle(canvas, 333, 82, 9, red);

        var shield = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 130,120 L 490,120 L 465,390 Q 450,515 310,605 Q 170,515 155,390 Z"),
            Fill = blue,
            Stroke = gold,
            StrokeThickness = 10
        };
        canvas.Children.Add(shield);

        AddCircle(canvas, 360, 172, 26, gold);
        for (int i = 0; i < 8; i++)
        {
            var angle = i * Math.PI / 4;
            var ray = new Line
            {
                X1 = 360 + Math.Cos(angle) * 34,
                Y1 = 172 + Math.Sin(angle) * 34,
                X2 = 360 + Math.Cos(angle) * 47,
                Y2 = 172 + Math.Sin(angle) * 47,
                Stroke = gold,
                StrokeThickness = 4
            };
            canvas.Children.Add(ray);
        }

        canvas.Children.Add(new Polygon
        {
            Points = new PointCollection { new(165,285), new(245,190), new(315,285) },
            Fill = new SolidColorBrush(Color.FromRgb(190, 199, 201)),
            Stroke = gold, StrokeThickness = 3
        });
        canvas.Children.Add(new Polygon
        {
            Points = new PointCollection { new(235,285), new(330,205), new(425,285) },
            Fill = new SolidColorBrush(Color.FromRgb(130, 151, 166)),
            Stroke = gold, StrokeThickness = 3
        });

        var wolf = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 185,385 Q 205,340 255,350 L 280,320 L 305,347 Q 350,335 385,370 L 420,365 L 402,392 L 425,410 L 385,420 Q 350,460 295,438 L 260,455 L 235,430 L 195,425 Z"),
            Fill = gold,
            Stroke = new SolidColorBrush(Color.FromRgb(242, 216, 150)),
            StrokeThickness = 3
        };
        canvas.Children.Add(wolf);
        AddCircle(canvas, 375, 384, 5, red);

        // Forest silhouettes
        foreach (var x in new[] { 185.0, 215.0, 405.0, 435.0 })
        {
            canvas.Children.Add(new Polygon
            {
                Points = new PointCollection { new(x,475), new(x+14,430), new(x+28,475) },
                Fill = new SolidColorBrush(Color.FromRgb(43, 91, 76)),
                Stroke = gold, StrokeThickness = 1.5
            });
            canvas.Children.Add(new Rectangle
            {
                Width = 7, Height = 17, Fill = gold,
                Margin = new Thickness(0)
            });
            var trunk = new Rectangle { Width = 6, Height = 18, Fill = gold };
            Canvas.SetLeft(trunk, x + 11);
            Canvas.SetTop(trunk, 470);
            canvas.Children.Add(trunk);
        }

        // Oak leaves framing the shield
        for (int i = 0; i < 4; i++)
        {
            var leftLeaf = new Ellipse { Width = 18, Height = 10, Fill = gold, RenderTransform = new RotateTransform(-35) };
            Canvas.SetLeft(leftLeaf, 112 + i * 8);
            Canvas.SetTop(leftLeaf, 260 + i * 48);
            canvas.Children.Add(leftLeaf);
            var rightLeaf = new Ellipse { Width = 18, Height = 10, Fill = gold, RenderTransform = new RotateTransform(35) };
            Canvas.SetLeft(rightLeaf, 490 - i * 8);
            Canvas.SetTop(rightLeaf, 260 + i * 48);
            canvas.Children.Add(rightLeaf);
        }

        AddLabel(canvas, "СИНЮШКИНЫ", 70, 620, 480, 34, 25, blue, true, TextAlignment.Center);
        AddLabel(canvas, "Наш род — наша сила, наша история, наше будущее", 45, 657, 530, 28, 14, blue, false, TextAlignment.Center);

        // Personal emblem, deliberately outside the family shield.
        var axe1 = new Line { X1 = 278, Y1 = 710, X2 = 300, Y2 = 686, Stroke = red, StrokeThickness = 5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        var axe2 = new Line { X1 = 322, Y1 = 710, X2 = 300, Y2 = 686, Stroke = red, StrokeThickness = 5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        canvas.Children.Add(axe1);
        canvas.Children.Add(axe2);
        AddLabel(canvas, "Пожарные топоры — личный знак владельца, не символ рода", 40, 724, 540, 22, 10, blue, false, TextAlignment.Center);

        var window = new Window
        {
            Title = "Герб рода Синюшкиных",
            Width = 680,
            Height = 820,
            MinWidth = 620,
            MinHeight = 700,
            Owner = this,
            Background = canvas.Background,
            Content = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = canvas
            }
        };
        window.ShowDialog();
    }

    private static void AddCircle(Canvas canvas, double x, double y, double size, Brush fill)
    {
        var circle = new Ellipse { Width = size, Height = size, Fill = fill };
        Canvas.SetLeft(circle, x);
        Canvas.SetTop(circle, y);
        canvas.Children.Add(circle);
    }

    private static void AddLabel(Canvas canvas, string text, double x, double y, double width, double height,
        double size, Brush brush, bool bold, TextAlignment alignment)
    {
        var label = new TextBlock
        {
            Text = text, Width = width, Height = height, FontSize = size,
            Foreground = brush, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            TextAlignment = alignment, TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        Canvas.SetLeft(label, x);
        Canvas.SetTop(label, y);
        canvas.Children.Add(label);
    }
}