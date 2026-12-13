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
        // Показываем оригинальную иллюстрацию из корня проекта без перерисовки.
        var imagePath = System.IO.Path.Combine(AppContext.BaseDirectory, "Герб с воющим волком и горами.png");
        if (!System.IO.File.Exists(imagePath))
        {
            MessageBox.Show("Файл герба не найден: " + imagePath, "Герб рода Синюшкиных",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var bitmap = new System.Windows.Media.Imaging.BitmapImage();
        bitmap.BeginInit();
        bitmap.UriSource = new Uri(imagePath, UriKind.Absolute);
        bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
        bitmap.EndInit();
        bitmap.Freeze();

        var image = new Image
        {
            Source = bitmap,
            Stretch = System.Windows.Media.Stretch.Uniform,
            SnapsToDevicePixels = true
        };
        var window = new Window
        {
            Title = "Герб рода Синюшкиных",
            Width = 900,
            Height = 940,
            MinWidth = 500,
            MinHeight = 550,
            Owner = this,
            Background = new SolidColorBrush(Color.FromRgb(8, 19, 34)),
            Content = new Viewbox
            {
                Stretch = System.Windows.Media.Stretch.Uniform,
                Child = image,
                Margin = new Thickness(18)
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