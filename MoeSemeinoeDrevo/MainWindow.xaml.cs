using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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

    private void MainSearch_TextChanged(object s, TextChangedEventArgs e)
    {
        if (Selected is null || PeopleGrid is null) return;
        var query = MainSearchBox.Text.Trim();
        var people = repo.GetPeople(Selected.Id);
        PeopleGrid.ItemsSource = query.Length == 0 ? people : people.Where(p =>
            string.Join(" ", p.FullName, p.MaidenName, p.BirthDate, p.BirthPlace,
                p.DeathDate, p.DeathPlace, p.Notes, p.Evidence)
            .Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
    }

    private void ExportGedcom_Click(object s, RoutedEventArgs e)
    {
        var people = Selected is null ? repo.GetAllPeople() : repo.GetPeople(Selected.Id);
        if (people.Count == 0) return;
        var ids = people.ToDictionary(p => p.Id, p => "I" + p.Id);
        var links = repo.GetRelationships().Where(r => ids.ContainsKey(r.PersonId) && ids.ContainsKey(r.RelatedPersonId)).ToList();
        var spousePairs = links.Where(r => r.RelationType == "супруги")
            .Select(r => (A: Math.Min(r.PersonId, r.RelatedPersonId), B: Math.Max(r.PersonId, r.RelatedPersonId)))
            .Distinct().ToList();
        var parentPairs = links.Where(r => r.RelationType == "родитель")
            .Select(r => (Parent: r.PersonId, Child: r.RelatedPersonId)).Distinct().ToList();
        var families = new List<(long? Husband, long? Wife, List<long> Children)>();
        foreach (var pair in spousePairs)
        {
            var children = parentPairs.Where(p =>
                (p.Parent == pair.A && spousePairs.Any(sp => sp.A == pair.A && sp.B == pair.B)) ||
                (p.Parent == pair.B && spousePairs.Any(sp => sp.A == pair.A && sp.B == pair.B)))
                .Select(p => p.Child).Distinct().ToList();
            families.Add((pair.A, pair.B, children));
        }
        foreach (var parent in parentPairs.Where(p => !spousePairs.Any(sp => sp.A == p.Parent || sp.B == p.Parent)))
            families.Add((parent.Parent, null, new List<long> { parent.Child }));

        var sb = new StringBuilder();
        sb.AppendLine("0 HEAD").AppendLine("1 SOUR MOESEMEINOEDREVO").AppendLine("1 GEDC")
          .AppendLine("2 VERS 5.5.1").AppendLine("1 CHAR UTF-8");
        foreach (var person in people)
        {
            sb.AppendLine($"0 @{ids[person.Id]}@ INDI");
            var parts = person.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var surname = parts.Length > 0 ? parts[0] : "";
            var given = parts.Length > 1 ? string.Join(" ", parts.Skip(1)) : "";
            sb.AppendLine($"1 NAME {EscapeGedcom(given)} /{EscapeGedcom(surname)}/");
            if (!string.IsNullOrWhiteSpace(person.BirthDate))
                sb.AppendLine("1 BIRT").AppendLine("2 DATE " + GedcomDate(person.BirthDate!));
            if (!string.IsNullOrWhiteSpace(person.BirthPlace))
                sb.AppendLine("2 PLAC " + EscapeGedcom(person.BirthPlace!));
            if (!string.IsNullOrWhiteSpace(person.DeathDate))
                sb.AppendLine("1 DEAT").AppendLine("2 DATE " + GedcomDate(person.DeathDate!));
            if (!string.IsNullOrWhiteSpace(person.DeathPlace))
                sb.AppendLine("2 PLAC " + EscapeGedcom(person.DeathPlace!));
            if (!string.IsNullOrWhiteSpace(person.Notes))
                sb.AppendLine("1 NOTE " + EscapeGedcom(person.Notes!));
            if (!string.IsNullOrWhiteSpace(person.Evidence))
                sb.AppendLine("1 SOUR " + EscapeGedcom(person.Evidence!));
            foreach (var familyIndex in families.Select((f, i) => (f, i)).Where(x =>
                x.f.Husband == person.Id || x.f.Wife == person.Id || x.f.Children.Contains(person.Id)))
                sb.AppendLine($"1 {(familyIndex.f.Children.Contains(person.Id) ? "FAMC" : "FAMS")} @F{familyIndex.i + 1}@");
        }
        for (int i = 0; i < families.Count; i++)
        {
            var family = families[i];
            sb.AppendLine($"0 @F{i + 1}@ FAM");
            if (family.Husband.HasValue) sb.AppendLine("1 HUSB @" + ids[family.Husband.Value] + "@");
            if (family.Wife.HasValue) sb.AppendLine("1 WIFE @" + ids[family.Wife.Value] + "@");
            foreach (var child in family.Children) sb.AppendLine("1 CHIL @" + ids[child] + "@");
        }
        sb.AppendLine("0 TRLR");
        var save = new SaveFileDialog { Filter = "GEDCOM (*.ged)|*.ged", FileName = (Selected?.Name ?? "family") + ".ged", Title = "Экспорт семейного дерева" };
        if (save.ShowDialog(this) == true)
        {
            File.WriteAllText(save.FileName, sb.ToString(), new UTF8Encoding(true));
            MessageBox.Show("Файл GEDCOM сохранён. Его можно импортировать в совместимые генеалогические программы.",
                "Экспорт завершён", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private static string EscapeGedcom(string value) =>
        value.Replace("@", "@@").Replace("\\r", " ").Replace("\\n", " ").Trim();

    private static string GedcomDate(string value)
    {
        if (DateTime.TryParse(value, out var date)) return date.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture).ToUpperInvariant();
        if (int.TryParse(value, out var year) && year > 0) return year.ToString();
        return EscapeGedcom(value);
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


    private void EditPerson_Click(object s, RoutedEventArgs e)
    {
        if (PeopleGrid.SelectedItem is not Person person)
        {
            MessageBox.Show("Сначала выберите родственника в списке.", "Карточка родственника",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        EditPerson(person);
    }

    private void PeopleGrid_MouseDoubleClick(object s, MouseButtonEventArgs e)
    {
        if (PeopleGrid.SelectedItem is Person person) EditPerson(person);
    }

    private void EditPerson(Person person)
    {
        var dialog = new Window
        {
            Title = "Карточка родственника — " + person.FullName,
            Width = 780, Height = 860, MinWidth = 640, MinHeight = 650,
            Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = BrushFrom("#FFF3F0E7"), ResizeMode = ResizeMode.CanResize
        };
        var name = Field(person.FullName);
        var maiden = Field(person.MaidenName);
        var birth = Field(person.BirthDate);
        var birthPlace = Field(person.BirthPlace);
        var death = Field(person.DeathDate);
        var deathPlace = Field(person.DeathPlace);
        var photo = Field(person.PhotoPath);
        var notes = Field(person.Notes, true);
        var evidence = Field(person.Evidence, true);

        // Родители и дети редактируются прямо в карточке. Связи сохраняются
        // направленно: родитель -> текущий человек и текущий человек -> ребёнок.
        var allPeople = repo.GetAllPeople().Where(p => p.Id != person.Id)
            .OrderBy(p => p.FullName).ToList();
        var existingRelations = repo.GetRelationships();
        var parentIds = existingRelations
            .Where(r => r.RelationType == "родитель" && r.RelatedPersonId == person.Id)
            .Select(r => r.PersonId).ToHashSet();
        var childIds = existingRelations
            .Where(r => r.RelationType == "родитель" && r.PersonId == person.Id)
            .Select(r => r.RelatedPersonId).ToHashSet();
        var siblingTypes = new HashSet<string>(StringComparer.Ordinal)
            { "сиблинг", "брат/сестра", "брат", "сестра" };
        var siblingIds = existingRelations
            .Where(r => siblingTypes.Contains(r.RelationType) &&
                (r.PersonId == person.Id || r.RelatedPersonId == person.Id))
            .Select(r => r.PersonId == person.Id ? r.RelatedPersonId : r.PersonId)
            .ToHashSet();

        ListBox CreateRelationPicker(HashSet<long> selectedIds)
        {
            var picker = new ListBox { Height = 112, Margin = new Thickness(6, 4, 6, 8),
                BorderBrush = BrushFrom("#FFD0C7B5"), Background = Brushes.White };
            foreach (var relative in allPeople)
            {
                var check = new CheckBox
                {
                    Content = relative.FullName,
                    Tag = relative.Id,
                    IsChecked = selectedIds.Contains(relative.Id),
                    Margin = new Thickness(5, 3, 5, 3),
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                picker.Items.Add(check);
            }
            return picker;
        }
        var parentsPicker = CreateRelationPicker(parentIds);
        var childrenPicker = CreateRelationPicker(childIds);
        var siblingsPicker = CreateRelationPicker(siblingIds);

        HashSet<long> SelectedIds(ListBox picker) => picker.Items
            .OfType<CheckBox>().Where(check => check.IsChecked == true)
            .Select(check => (long)check.Tag).ToHashSet();

        var photoButton = new Button { Content = "Выбрать фото…", Width = 145, Background = BrushFrom("#FF56745B"), Foreground = Brushes.White, Margin = new Thickness(6) };
        photoButton.Click += (_, __) =>
        {
            var picker = new OpenFileDialog { Title = "Выберите фотографию родственника", Filter = "Изображения|*.png;*.jpg;*.jpeg;*.bmp;*.webp|Все файлы|*.*" };
            if (picker.ShowDialog(dialog) == true) photo.Text = picker.FileName;
        };
        var form = new Grid { Margin = new Thickness(18) };
        form.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        form.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < 9; i++) form.RowDefinitions.Add(new RowDefinition { Height = i >= 6 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        AddField(form, "ФИО", name, 0, 0);
        AddField(form, "Девичья фамилия", maiden, 0, 1);
        AddField(form, "Дата рождения", birth, 1, 0);
        AddField(form, "Место рождения", birthPlace, 1, 1);
        AddField(form, "Дата смерти", death, 2, 0);
        AddField(form, "Место смерти", deathPlace, 2, 1);
        var photoPanel = new DockPanel { Margin = new Thickness(6, 8, 6, 8), LastChildFill = true };
        DockPanel.SetDock(photoButton, Dock.Right); photoPanel.Children.Add(photoButton);
        photoPanel.Children.Add(photo);
        AddField(form, "Фотография (путь к файлу)", photoPanel, 3, 0, 2);
        AddField(form, "Биография и воспоминания", notes, 4, 0, 2);
        AddField(form, "Источник и достоверность сведений", evidence, 5, 0, 2);
        AddField(form, "Родители (отметьте всех известных)", parentsPicker, 6, 0, 2);
        AddField(form, "Дети (отметьте всех известных)", childrenPicker, 7, 0, 2);
        AddField(form, "Братья и сёстры (отметьте всех известных)", siblingsPicker, 8, 0, 2);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(18, 0, 18, 16) };
        var save = new Button { Content = "Сохранить карточку", Width = 175, Background = BrushFrom("#FF476B56"), Foreground = Brushes.White, IsDefault = true };
        var cancel = new Button { Content = "Отмена", Width = 100, Background = BrushFrom("#FF777777"), Foreground = Brushes.White, IsCancel = true };
        footer.Children.Add(save); footer.Children.Add(cancel);
        save.Click += (_, __) =>
        {
            if (string.IsNullOrWhiteSpace(name.Text))
            {
                MessageBox.Show("Укажите ФИО родственника."); return;
            }
            person.FullName = name.Text.Trim();
            person.MaidenName = NullIfEmpty(maiden.Text);
            person.BirthDate = NullIfEmpty(birth.Text);
            person.BirthPlace = NullIfEmpty(birthPlace.Text);
            person.DeathDate = NullIfEmpty(death.Text);
            person.DeathPlace = NullIfEmpty(deathPlace.Text);
            person.PhotoPath = NullIfEmpty(photo.Text);
            person.Notes = NullIfEmpty(notes.Text);
            person.Evidence = NullIfEmpty(evidence.Text);
            repo.UpdatePerson(person);

            var selectedParents = SelectedIds(parentsPicker);
            var selectedChildren = SelectedIds(childrenPicker);
            var selectedSiblings = SelectedIds(siblingsPicker);
            var currentLinks = repo.GetRelationships()
                .Where(r => r.RelationType == "родитель").ToList();

            // Удаляем только снятые в карточке связи, остальные родственные
            // отношения (супруги, братья/сёстры и т. п.) не затрагиваем.
            foreach (var link in currentLinks.Where(r =>
                (r.RelatedPersonId == person.Id && !selectedParents.Contains(r.PersonId)) ||
                (r.PersonId == person.Id && !selectedChildren.Contains(r.RelatedPersonId))))
                repo.DeleteRelationship(link.Id);

            currentLinks = repo.GetRelationships().Where(r => r.RelationType == "родитель").ToList();
            foreach (var parentId in selectedParents)
                if (!currentLinks.Any(r => r.PersonId == parentId && r.RelatedPersonId == person.Id))
                    repo.AddRelationshipManual(parentId, person.Id, "родитель");
            foreach (var childId in selectedChildren)
                if (!currentLinks.Any(r => r.PersonId == person.Id && r.RelatedPersonId == childId))
                    repo.AddRelationshipManual(person.Id, childId, "родитель");

            // Связь между братьями и сёстрами двусторонняя. Удаляем только
            // sibling-связи текущего человека, не затрагивая родителей и супругов.
            foreach (var link in repo.GetRelationships().Where(r =>
                siblingTypes.Contains(r.RelationType) &&
                (r.PersonId == person.Id || r.RelatedPersonId == person.Id)).ToList())
                repo.DeleteRelationship(link.Id);
            foreach (var siblingId in selectedSiblings)
            {
                repo.AddRelationshipManual(person.Id, siblingId, "сиблинг");
                repo.AddRelationshipManual(siblingId, person.Id, "сиблинг");
            }

            dialog.DialogResult = true;
        };
        var root = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = form };
        root.Children.Add(scroll);
        dialog.Content = root;
        if (dialog.ShowDialog() == true)
        {
            if (Selected != null) PeopleGrid.ItemsSource = repo.GetPeople(Selected.Id);
        }
    }

    private static TextBox Field(string? value, bool multiline = false) => new TextBox
    {
        Text = value ?? "", Margin = new Thickness(6, 8, 6, 8), Padding = new Thickness(9),
        MinHeight = multiline ? 90 : 36, AcceptsReturn = multiline, TextWrapping = TextWrapping.Wrap,
        VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled
    };

    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void AddField(Grid grid, string label, UIElement input, int row, int column, int span = 1)
    {
        var panel = new StackPanel { Margin = new Thickness(2) };
        panel.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Foreground = BrushFrom("#FF425B49"), Margin = new Thickness(6, 5, 6, 0) });
        panel.Children.Add(input);
        Grid.SetRow(panel, row); Grid.SetColumn(panel, column); Grid.SetColumnSpan(panel, span);
        grid.Children.Add(panel);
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
        var rels = repo.GetRelationships();
        if (people.Count == 0) { MessageBox.Show("В базе пока нет родственников."); return; }

        const double cw = 230, ch = 126, gapX = 42, gapY = 145, left = 80, top = 125;
        var byId = people.ToDictionary(p => p.Id);
        var validRels = rels.Where(r => byId.ContainsKey(r.PersonId) && byId.ContainsKey(r.RelatedPersonId)).ToList();
        var parentLinks = validRels.Where(r => r.RelationType == "родитель").ToList();
        var spouseLinks = validRels.Where(r => r.RelationType == "супруги").ToList();
        // В старых версиях приложения один и тот же тип sibling-связи записывался
        // как «сиблинг» и «брат/сестра». Оба варианта считаются равнозначными.
        var siblingLinks = validRels.Where(r =>
            r.RelationType == "сиблинг" || r.RelationType == "брат/сестра" ||
            r.RelationType == "брат" || r.RelationType == "сестра").ToList();

        var children = people.ToDictionary(p => p.Id,
            p => parentLinks.Where(r => r.PersonId == p.Id).Select(r => r.RelatedPersonId).Distinct().ToList());
        var parentIds = people.ToDictionary(p => p.Id,
            p => parentLinks.Where(r => r.RelatedPersonId == p.Id).Select(r => r.PersonId).Distinct().ToList());

        // Компоненты связности нужны, чтобы независимые семейные ветви не сливались
        // в одну общую «семью». Супружество и sibling-связи тоже объединяют компонент.
        var neighbours = people.ToDictionary(p => p.Id, _ => new HashSet<long>());
        foreach (var r in validRels)
        {
            neighbours[r.PersonId].Add(r.RelatedPersonId);
            neighbours[r.RelatedPersonId].Add(r.PersonId);
        }
        var componentOf = new Dictionary<long, int>();
        var components = new List<List<long>>();
        foreach (var person in people.OrderBy(p => p.FullName))
        {
            if (componentOf.ContainsKey(person.Id)) continue;
            var component = new List<long>();
            var pending = new Queue<long>();
            pending.Enqueue(person.Id);
            var componentId = components.Count;
            componentOf[person.Id] = componentId;
            while (pending.Count > 0)
            {
                var id = pending.Dequeue();
                component.Add(id);
                foreach (var neighbour in neighbours[id])
                    if (!componentOf.ContainsKey(neighbour))
                    {
                        componentOf[neighbour] = componentId;
                        pending.Enqueue(neighbour);
                    }
            }
            components.Add(component);
        }

        // Сначала поколения по направленным связям «родитель -> ребёнок».
        // Затем братья/сёстры выравниваются на одном уровне. После выравнивания
        // ещё раз распространяются поколения на детей. При цикле не придумываем
        // глубину: компонент помечается как требующий проверки связей.
        var generation = people.ToDictionary(p => p.Id, _ => 0);
        var invalidComponents = new HashSet<int>();
        foreach (var component in components)
        {
            var ids = component.ToHashSet();
            var roots = component.Where(id => parentIds[id].Count == 0).ToList();
            if (roots.Count == 0 && component.Any(id => parentIds[id].Count > 0))
            {
                invalidComponents.Add(componentOf[component[0]]);
                continue;
            }
            var changed = false;
            for (int pass = 0; pass < component.Count; pass++)
            {
                changed = false;
                foreach (var parent in component)
                    foreach (var child in children[parent].Where(ids.Contains))
                    {
                        var next = generation[parent] + 1;
                        if (next > generation[child]) { generation[child] = next; changed = true; }
                    }
                foreach (var link in siblingLinks.Where(r => ids.Contains(r.PersonId) && ids.Contains(r.RelatedPersonId)))
                {
                    var sameLevel = Math.Max(generation[link.PersonId], generation[link.RelatedPersonId]);
                    if (generation[link.PersonId] != sameLevel || generation[link.RelatedPersonId] != sameLevel)
                    {
                        generation[link.PersonId] = sameLevel;
                        generation[link.RelatedPersonId] = sameLevel;
                        changed = true;
                    }
                }
                if (!changed) break;
            }
            if (changed) invalidComponents.Add(componentOf[component[0]]);
        }

        var spouse = new Dictionary<long,long>();
        foreach (var r in spouseLinks)
        {
            spouse.TryAdd(r.PersonId, r.RelatedPersonId);
            spouse.TryAdd(r.RelatedPersonId, r.PersonId);
        }

        // Размещаем каждую связанную ветвь отдельным горизонтальным блоком.
        // Внутри блока поколения идут сверху вниз, супруги — рядом, сиблинги —
        // на одном уровне. Несвязанные люди остаются самостоятельными блоками.
        var ordered = new List<List<Person>>();
        var generationRows = new List<int>();
        double nextComponentX = left;
        foreach (var component in components)
        {
            var levels = component.GroupBy(id => generation[id]).OrderBy(g => g.Key).ToList();
            var componentRows = new List<List<Person>>();
            double componentWidth = 0;
            foreach (var level in levels)
            {
                var rest = level.Select(id => byId[id])
                    .OrderBy(p => p.BirthDate ?? "9999").ThenBy(p => p.FullName)
                    .ToDictionary(p => p.Id);
                var row = new List<Person>();
                while (rest.Count > 0)
                {
                    var p = rest.Values.First();
                    row.Add(p);
                    rest.Remove(p.Id);
                    if (spouse.TryGetValue(p.Id, out var mate) && rest.TryGetValue(mate, out var partner))
                    {
                        row.Add(partner);
                        rest.Remove(mate);
                    }
                }
                componentWidth = Math.Max(componentWidth, row.Count * (cw + gapX));
                componentRows.Add(row);
                generationRows.Add(level.Key);
            }
            foreach (var row in componentRows)
                ordered.Add(row);
            nextComponentX += componentWidth + 150;
        }

        var pos = new Dictionary<long,Point>();
        double width = 1100;
        // Выкладка компонентов по горизонтали: уровни каждого компонента остаются
        // вертикально согласованными, а независимые ветви не накладываются друг на друга.
        double componentLeft = left;
        foreach (var component in components)
        {
            var levels = component.GroupBy(id => generation[id]).OrderBy(g => g.Key).ToList();
            double componentWidth = Math.Max(cw + gapX,
                levels.Max(level => level.Count() * (cw + gapX)));
            foreach (var level in levels)
            {
                var rest = level.Select(id => byId[id])
                    .OrderBy(p => p.BirthDate ?? "9999").ThenBy(p => p.FullName)
                    .ToDictionary(p => p.Id);
                var row = new List<Person>();
                while (rest.Count > 0)
                {
                    var p = rest.Values.First();
                    row.Add(p);
                    rest.Remove(p.Id);
                    if (spouse.TryGetValue(p.Id, out var mate) && rest.TryGetValue(mate, out var partner))
                    {
                        row.Add(partner);
                        rest.Remove(mate);
                    }
                }
                for (int x = 0; x < row.Count; x++)
                    pos[row[x].Id] = new Point(componentLeft + x * (cw + gapX),
                        top + level.Key * (ch + gapY));
            }
            componentLeft += componentWidth + 150;
        }
        width = Math.Max(width, componentLeft + 80);
        // Восстанавливаем сохранённые пользователем координаты после расчёта
        // автоматической раскладки. Так перетаскивание переживает закрытие окна
        // и повторный запуск приложения, а новые родственники получают позиции
        // по автоматической схеме до первого ручного перемещения.
        var savedLayout = repo.GetPersonLayout();
        foreach (var saved in savedLayout)
            if (pos.ContainsKey(saved.Key) &&
                double.IsFinite(saved.Value.X) && double.IsFinite(saved.Value.Y) &&
                saved.Value.X >= 0 && saved.Value.Y >= 0)
                pos[saved.Key] = new Point(saved.Value.X, saved.Value.Y);
                var maxRight = pos.Values.Count == 0 ? 1100 : pos.Values.Max(p => p.X) + cw + 100;
        var maxBottom = pos.Values.Count == 0 ? 900 : pos.Values.Max(p => p.Y) + ch + 230;
        width = Math.Max(width, maxRight);
        var height = Math.Max(top + (generation.Values.DefaultIfEmpty(0).Max() + 1) * (ch + gapY) + 230, maxBottom);
        var canvas = new Canvas { Width = width, Height = height, Background = new SolidColorBrush(Color.FromRgb(248,239,218)) };

        var treeImage = System.IO.Path.Combine(AppContext.BaseDirectory, "drev.jpg");
        if (System.IO.File.Exists(treeImage))
            canvas.Background = new ImageBrush { ImageSource = new System.Windows.Media.Imaging.BitmapImage(new Uri(treeImage)), Stretch = Stretch.UniformToFill, Opacity = 0.16 };

        var heading = new TextBlock { Text = "СЕМЕЙНОЕ ДРЕВО", FontSize = 28, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(105,68,31)) };
        Canvas.SetLeft(heading,left); Canvas.SetTop(heading,22); canvas.Children.Add(heading);
        var note = new TextBlock { Text = "Поколения и линии родства построены по записям SQLite. Отдельно стоящие карточки пока не имеют подтверждённой связи.", FontSize = 12, Foreground = Brushes.SaddleBrown };
        Canvas.SetLeft(note,left); Canvas.SetTop(note,68); canvas.Children.Add(note);

        // Цветные полосы поколений и подписи ветвей помогают читать большую родословную.
        var generationPalette = new[]
        {
            Color.FromArgb(48, 103, 137, 104), Color.FromArgb(42, 190, 151, 91),
            Color.FromArgb(42, 104, 133, 165), Color.FromArgb(42, 159, 112, 139)
        };
        foreach (var level in ordered.SelectMany(row => row).GroupBy(person => generation[person.Id]).OrderBy(group => group.Key))
        {
            var topY = level.Min(person => pos[person.Id].Y) - 24;
            var bottomY = level.Max(person => pos[person.Id].Y) + ch + 14;
            var band = new Border
            {
                Width = Math.Max(700, width - 70), Height = bottomY - topY,
                CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(generationPalette[level.Key % generationPalette.Length]),
                BorderBrush = new SolidColorBrush(Color.FromArgb(90, 112, 94, 65)),
                BorderThickness = new Thickness(1), IsHitTestVisible = false,
                Child = new TextBlock
                {
                    Text = $"ПОКОЛЕНИЕ {level.Key + 1}",
                    FontSize = 11, FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(83, 76, 58)),
                    Margin = new Thickness(14, 5, 0, 0), VerticalAlignment = VerticalAlignment.Top
                }
            };
            Canvas.SetLeft(band, 35); Canvas.SetTop(band, topY);
            Canvas.SetZIndex(band, -5);
            canvas.Children.Insert(0, band);
        }
        var treeNames = repo.GetTrees().ToDictionary(tree => tree.Id, tree => tree.Name);

        // Линии связей обновляются при перетаскивании карточек.
        var parentLines = new List<(Relationship Rel, Polyline Shape)>();
        var spouseLines = new List<(Relationship Rel, Line Shape)>();
        foreach (var r in parentLinks)
        {
            if (!pos.ContainsKey(r.PersonId) || !pos.ContainsKey(r.RelatedPersonId)) continue;
            var line = new Polyline { Stroke = new SolidColorBrush(Color.FromRgb(92,117,67)), StrokeThickness = 3, IsHitTestVisible = false };
            parentLines.Add((r, line));
            canvas.Children.Add(line);
        }
        foreach (var r in spouseLinks)
        {
            if (!pos.ContainsKey(r.PersonId) || !pos.ContainsKey(r.RelatedPersonId)) continue;
            var line = new Line { Stroke=new SolidColorBrush(Color.FromRgb(167,91,65)), StrokeThickness=3, StrokeDashArray=new DoubleCollection { 3,2 }, IsHitTestVisible = false };
            spouseLines.Add((r, line));
            canvas.Children.Add(line);
        }
        void RefreshLines()
        {
            foreach (var item in parentLines)
            {
                var p = pos[item.Rel.PersonId]; var child = pos[item.Rel.RelatedPersonId];
                item.Shape.Points = new PointCollection { new Point(p.X+cw/2,p.Y+ch), new Point(p.X+cw/2,p.Y+ch+gapY/2), new Point(child.X+cw/2,child.Y-gapY/2), new Point(child.X+cw/2,child.Y) };
            }
            foreach (var item in spouseLines)
            {
                var p = pos[item.Rel.PersonId]; var q = pos[item.Rel.RelatedPersonId];
                item.Shape.X1=p.X+cw; item.Shape.Y1=p.Y+ch/2; item.Shape.X2=q.X; item.Shape.Y2=q.Y+ch/2;
            }
        }
        RefreshLines();

        Window? treeWindow = null;
        var cardsById = new Dictionary<long, Border>();
        foreach (var person in people)
        {
            var p = pos[person.Id];
            var dates = "Рождение: " + (person.BirthDate ?? "неизвестно");
            if (!string.IsNullOrWhiteSpace(person.DeathDate)) dates += " · Смерть: " + person.DeathDate;
            if (!string.IsNullOrWhiteSpace(person.BirthPlace)) dates += "\n" + person.BirthPlace;
            var initials = string.Join("", person.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(part => part.Substring(0, 1).ToUpperInvariant()));
            var portrait = new Border
            {
                Width = 58, Height = 58, CornerRadius = new CornerRadius(29), Background = new SolidColorBrush(Color.FromRgb(177,139,85)),
                Margin = new Thickness(0,0,10,0), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = initials, FontSize = 19, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            if (!string.IsNullOrWhiteSpace(person.PhotoPath) && File.Exists(person.PhotoPath))
            {
                try
                {
                    var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                    bitmap.BeginInit(); bitmap.UriSource = new Uri(person.PhotoPath, UriKind.Absolute);
                    bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bitmap.EndInit(); bitmap.Freeze();
                    portrait.Child = new Image { Source = bitmap, Stretch = Stretch.UniformToFill, Clip = new EllipseGeometry(new Rect(0,0,58,58)) };
                }
                catch { }
            }
            var branchName = treeNames.GetValueOrDefault(person.TreeId, "Семейная ветвь");
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = {
                new TextBlock { Text="ВЕТВЬ · " + branchName.ToUpperInvariant(), FontSize=8, FontWeight=FontWeights.Bold, Foreground=new SolidColorBrush(Color.FromRgb(145,105,53)), TextTrimming=TextTrimming.CharacterEllipsis },
                new TextBlock { Text=(string.IsNullOrWhiteSpace(person.DeathDate) ? "🌱 Жив" : "🕯 Память") + (person.BirthDate == null ? "" : "  ·  " + person.BirthDate), FontSize=9, Foreground=new SolidColorBrush(Color.FromRgb(92,117,67)), Margin=new Thickness(0,2,0,1) },
                new TextBlock { Text=person.FullName, FontSize=13, FontWeight=FontWeights.Bold, Foreground=new SolidColorBrush(Color.FromRgb(76,48,24)), TextWrapping=TextWrapping.Wrap },
                new TextBlock { Text=dates, FontSize=9, Margin=new Thickness(0,4,0,0), Foreground=Brushes.DimGray, TextWrapping=TextWrapping.Wrap },
                new TextBlock { Text=person.MaidenName == null ? "" : "Урождённая: "+person.MaidenName, FontSize=9, FontStyle=FontStyles.Italic }
            }};
            var cardContent = new Grid();
            cardContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cardContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(portrait,0); Grid.SetColumn(info,1);
            cardContent.Children.Add(portrait); cardContent.Children.Add(info);
            var card = new Border {
                Width=cw, Height=ch, Padding=new Thickness(10), CornerRadius=new CornerRadius(14),
                BorderBrush=new SolidColorBrush(Color.FromRgb(174,132,66)), BorderThickness=new Thickness(2),
                Background=new SolidColorBrush(Color.FromArgb(246,255,250,232)),
                Effect=new System.Windows.Media.Effects.DropShadowEffect { BlurRadius=14, ShadowDepth=3, Opacity=.24 },
                Child=cardContent,
                ToolTip = string.IsNullOrWhiteSpace(person.Notes) ? person.FullName : person.Notes
            };
            Canvas.SetLeft(card,p.X); Canvas.SetTop(card,p.Y); canvas.Children.Add(card);
            cardsById[person.Id] = card;

            var menu = new ContextMenu();
            var editCard = new MenuItem { Header = "✎ Изменить карточку…" };
            editCard.Click += (_, __) =>
            {
                EditPerson(person);
                treeWindow?.Close();
                ShowTree_Click(this, new RoutedEventArgs());
            };
            menu.Items.Add(editCard);
            var timelineItem = new MenuItem { Header = "⌛ Хронология жизни…" };
            timelineItem.Click += (_, __) => ShowPersonTimeline(person);
            menu.Items.Add(timelineItem);
            menu.Items.Add(new Separator());
            var addParent = new MenuItem { Header = "Добавить родителя…" };
            addParent.Click += (_, __) =>
            {
                var chosen = ChoosePerson(people.Where(x => x.Id != person.Id).ToList(), "Выбери родителя");
                if (chosen == null) return;
                repo.AddRelationshipManual(chosen.Id, person.Id, "родитель");
                treeWindow?.Close();
                ShowTree_Click(this, new RoutedEventArgs());
            };
            var addChild = new MenuItem { Header = "Добавить ребёнка…" };
            addChild.Click += (_, __) =>
            {
                var chosen = ChoosePerson(people.Where(x => x.Id != person.Id).ToList(), "Выбери ребёнка");
                if (chosen == null) return;
                repo.AddRelationshipManual(person.Id, chosen.Id, "родитель");
                treeWindow?.Close();
                ShowTree_Click(this, new RoutedEventArgs());
            };
            var addSpouse = new MenuItem { Header = "Добавить супруга / супругу…" };
            addSpouse.Click += (_, __) =>
            {
                var chosen = ChoosePerson(people.Where(x => x.Id != person.Id).ToList(), "Выбери супруга / супругу");
                if (chosen == null) return;
                repo.AddRelationshipManual(person.Id, chosen.Id, "супруги");
                treeWindow?.Close();
                ShowTree_Click(this, new RoutedEventArgs());
            };
            var deleteLink = new MenuItem { Header = "Удалить связь…" };
            deleteLink.Click += (_, __) =>
            {
                var links = repo.GetRelationships().Where(r => r.PersonId == person.Id || r.RelatedPersonId == person.Id).ToList();
                if (links.Count == 0) { MessageBox.Show("У этого человека пока нет связей."); return; }
                var chosenId = ChooseRelationship(links, byId);
                if (chosenId == null) return;
                var selectedLink = links.First(x => x.Id == chosenId.Value);
                repo.DeleteRelationship(selectedLink.Id);
                // Супружеская связь хранится в обе стороны, удаляем обе записи.
                if (selectedLink.RelationType == "супруги")
                {
                    var reverse = links.FirstOrDefault(x => x.PersonId == selectedLink.RelatedPersonId && x.RelatedPersonId == selectedLink.PersonId && x.RelationType == "супруги");
                    if (reverse != null) repo.DeleteRelationship(reverse.Id);
                }
                treeWindow?.Close();
                ShowTree_Click(this, new RoutedEventArgs());
            };
            menu.Items.Add(addParent);
            menu.Items.Add(addChild);
            menu.Items.Add(addSpouse);
            menu.Items.Add(new Separator());
            menu.Items.Add(deleteLink);
            card.ContextMenu = menu;

            // Перетаскивание карточки меняет координаты человека и сразу сохраняет их в SQLite.
            Point dragStart = new();
            Point original = new();
            bool dragging = false;
            card.Cursor = Cursors.SizeAll;
            card.MouseLeftButtonDown += (_, e) =>
            {
                dragging = true;
                dragStart = e.GetPosition(canvas);
                original = pos[person.Id];
                card.CaptureMouse();
                e.Handled = true;
            };
            card.MouseMove += (_, e) =>
            {
                if (!dragging || e.LeftButton != MouseButtonState.Pressed) return;
                var current = e.GetPosition(canvas);
                var next = new Point(Math.Max(0, original.X + current.X - dragStart.X), Math.Max(0, original.Y + current.Y - dragStart.Y));
                pos[person.Id] = next;
                Canvas.SetLeft(card, next.X); Canvas.SetTop(card, next.Y);
                RefreshLines();
            };
            card.MouseLeftButtonUp += (_, e) =>
            {
                if (!dragging) return;
                dragging = false;
                card.ReleaseMouseCapture();
                var final = pos[person.Id];
                repo.SavePersonPosition(person.Id, final.X, final.Y);
                canvas.Width = Math.Max(canvas.Width, final.X + cw + 100);
                canvas.Height = Math.Max(canvas.Height, final.Y + ch + 230);
                e.Handled = true;
            };
        }

        var coatPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Герб с воющим волком и горами.png");
        if (System.IO.File.Exists(coatPath))
        {
            var coat = new Image { Source=new System.Windows.Media.Imaging.BitmapImage(new Uri(coatPath)), Width=145, Height=165, Stretch=Stretch.Uniform };
            Canvas.SetLeft(coat,(width-145)/2); Canvas.SetTop(coat,height-185); canvas.Children.Add(coat);
        }
        // Масштабирование всего полотна: кнопки, ползунок и Ctrl + колесо мыши.
        double zoom = 1.0;
        var zoomText = new TextBlock { Text = "100%", VerticalAlignment = VerticalAlignment.Center, MinWidth = 48, Margin = new Thickness(8,0,0,0) };
        var zoomSlider = new Slider { Minimum = 0.25, Maximum = 2.5, Value = zoom, Width = 150, TickFrequency = 0.25, IsSnapToTickEnabled = false, VerticalAlignment = VerticalAlignment.Center };
        var zoomTransform = new ScaleTransform(zoom, zoom);
        canvas.LayoutTransform = zoomTransform;
        void SetZoom(double value)
        {
            zoom = Math.Max(0.25, Math.Min(2.5, value));
            zoomTransform.ScaleX = zoom;
            zoomTransform.ScaleY = zoom;
            zoomSlider.Value = zoom;
            zoomText.Text = $"{zoom:P0}";
        }
        var toolbar = new WrapPanel { Background = new SolidColorBrush(Color.FromRgb(236,224,201)), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
        var searchBox = new TextBox { Width = 190, Height = 34, Margin = new Thickness(8,5,8,5), Padding = new Thickness(8,5,8,5), VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "Поиск по ФИО, месту рождения и биографии" };
        searchBox.Text = "";
        var generationFilter = new ComboBox { Width = 170, Height = 34, Margin = new Thickness(5), VerticalContentAlignment = VerticalAlignment.Center };
        var generationLevels = generation.Values.Distinct().OrderBy(v => v).ToList();
        generationFilter.Items.Add("Все поколения");
        foreach (var levelNumber in generationLevels) generationFilter.Items.Add($"Поколение {levelNumber + 1}");
        generationFilter.SelectedIndex = 0;
        var darkTree = false;
        var themeButton = new Button { Content = "🌙 Ночной режим", Margin = new Thickness(5), Padding = new Thickness(10,5,10,5) };
        themeButton.Click += (_,__) =>
        {
            darkTree = !darkTree;
            canvas.Background = BrushFrom(darkTree ? "#FF202832" : "#FFF8EFDA");
            toolbar.Background = BrushFrom(darkTree ? "#FF303A46" : "#FFECE0C9");
            foreach (var cardItem in cardsById.Values)
            {
                cardItem.Background = BrushFrom(darkTree ? "#FF344253" : "#FFF6F1E2");
                cardItem.BorderBrush = BrushFrom(darkTree ? "#FFD6B16F" : "#FFAE8442");
                if (cardItem.Child is Grid cardGrid)
                    foreach (var tb in FindTextBlocks(cardGrid)) tb.Foreground = BrushFrom(darkTree ? "#FFF4F0E6" : "#FF4C3018");
            }
        };
        void ApplyCardFilters()
        {
            var query = searchBox.Text.Trim();
            var selectedLevel = generationFilter.SelectedIndex <= 0 ? (int?)null :
                generationLevels.ElementAtOrDefault(generationFilter.SelectedIndex - 1);
            foreach (var person in people)
            {
                var haystack = string.Join(" ", person.FullName, person.BirthPlace, person.DeathPlace, person.Notes, person.MaidenName);
                var match = query.Length == 0 || haystack.Contains(query, StringComparison.CurrentCultureIgnoreCase);
                var inGeneration = selectedLevel == null || generation[person.Id] == selectedLevel.Value;
                var card = cardsById[person.Id];
                card.BorderThickness = match && query.Length > 0 ? new Thickness(4) : new Thickness(2);
                card.BorderBrush = match && query.Length > 0 ? BrushFrom("#FFFFB52E") : BrushFrom(darkTree ? "#FFD6B16F" : "#FFAE8442");
                card.Opacity = match && inGeneration ? 1 : 0.18;
            }
        }
        searchBox.TextChanged += (_,__) => ApplyCardFilters();
        generationFilter.SelectionChanged += (_,__) => ApplyCardFilters();
        var minus = new Button { Content = "−", FontSize = 18, Width = 38, Margin = new Thickness(8,5,3,5), ToolTip = "Уменьшить масштаб" };
        var plus = new Button { Content = "+", FontSize = 18, Width = 38, Margin = new Thickness(3,5,8,5), ToolTip = "Увеличить масштаб" };
        var reset = new Button { Content = "Сбросить", Margin = new Thickness(8,5,3,5), Padding = new Thickness(10,3,10,3), ToolTip = "Масштаб 100%" };
        minus.Click += (_,__) => SetZoom(zoom / 1.2);
        plus.Click += (_,__) => SetZoom(zoom * 1.2);
        reset.Click += (_,__) => SetZoom(1.0);
        zoomSlider.ValueChanged += (_,__) => { if (Math.Abs(zoomSlider.Value - zoom) > 0.001) SetZoom(zoomSlider.Value); };
        toolbar.Children.Add(new TextBlock { Text = "⌕ Поиск", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8,0,0,0), FontWeight = FontWeights.SemiBold });
        toolbar.Children.Add(searchBox);
        toolbar.Children.Add(new TextBlock { Text = "Фильтр:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8,0,0,0) });
        toolbar.Children.Add(generationFilter);
        toolbar.Children.Add(themeButton);
        toolbar.Children.Add(minus);
        toolbar.Children.Add(plus);
        toolbar.Children.Add(reset);
        toolbar.Children.Add(new TextBlock { Text = "Масштаб:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12,0,6,0) });
        toolbar.Children.Add(zoomSlider);
        toolbar.Children.Add(zoomText);
        var scroller = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, PanningMode = PanningMode.Both, Content = canvas };
        // Перемещение всего полотна средней кнопкой мыши.
        Point panOrigin = new();
        double horizontalOrigin = 0, verticalOrigin = 0;
        bool panning = false;
        scroller.PreviewMouseDown += (_, e) =>
        {
            if (e.MiddleButton != MouseButtonState.Pressed) return;
            panning = true;
            panOrigin = e.GetPosition(scroller);
            horizontalOrigin = scroller.HorizontalOffset;
            verticalOrigin = scroller.VerticalOffset;
            scroller.CaptureMouse();
            scroller.Cursor = Cursors.SizeAll;
            e.Handled = true;
        };
        scroller.PreviewMouseMove += (_, e) =>
        {
            if (!panning || e.MiddleButton != MouseButtonState.Pressed) return;
            var current = e.GetPosition(scroller);
            scroller.ScrollToHorizontalOffset(horizontalOrigin + panOrigin.X - current.X);
            scroller.ScrollToVerticalOffset(verticalOrigin + panOrigin.Y - current.Y);
        };
        scroller.PreviewMouseUp += (_, e) =>
        {
            if (!panning) return;
            panning = false;
            scroller.ReleaseMouseCapture();
            scroller.Cursor = Cursors.Arrow;
            e.Handled = true;
        };
        scroller.PreviewMouseWheel += (_, e) =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                SetZoom(zoom * (e.Delta > 0 ? 1.1 : 1.0 / 1.1));
                e.Handled = true;
            }
        };
        // Мини-карта даёт обзор всей схемы и показывает текущее окно просмотра.
        var miniMap = new Grid { Width = 190, Height = 120, Margin = new Thickness(10), ClipToBounds = true };
        miniMap.Children.Add(new Rectangle { Fill = new VisualBrush(canvas) { Stretch = Stretch.Fill } });
        var miniViewport = new Rectangle { Stroke = BrushFrom("#FFE06A36"), StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromArgb(35,224,106,54)), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        miniMap.Children.Add(miniViewport);
        void UpdateMiniMap()
        {
            var sx = miniMap.Width / Math.Max(1, canvas.Width);
            var sy = miniMap.Height / Math.Max(1, canvas.Height);
            miniViewport.Width = Math.Max(8, scroller.ViewportWidth * sx);
            miniViewport.Height = Math.Max(8, scroller.ViewportHeight * sy);
            miniViewport.Margin = new Thickness(scroller.HorizontalOffset * sx, scroller.VerticalOffset * sy, 0, 0);
        }
        scroller.ScrollChanged += (_,__) => UpdateMiniMap();
        scroller.SizeChanged += (_,__) => UpdateMiniMap();
        miniMap.MouseLeftButtonDown += (_, e) =>
        {
            var point = e.GetPosition(miniMap);
            var sx = miniMap.Width / Math.Max(1, canvas.Width);
            var sy = miniMap.Height / Math.Max(1, canvas.Height);
            scroller.ScrollToHorizontalOffset(Math.Max(0, point.X / sx - scroller.ViewportWidth / 2));
            scroller.ScrollToVerticalOffset(Math.Max(0, point.Y / sy - scroller.ViewportHeight / 2));
            e.Handled = true;
        };
        miniMap.Cursor = Cursors.Hand;
        var mapPanel = new Border { Background = BrushFrom("#CCFFFFFF"), BorderBrush = BrushFrom("#FFB18B55"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12), Child = miniMap, ToolTip = "Мини-карта всего семейного древа" };
        var canvasHost = new Grid();
        canvasHost.Children.Add(scroller);
        canvasHost.Children.Add(mapPanel);
        var layout = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        layout.Children.Add(toolbar);
        layout.Children.Add(canvasHost);
        treeWindow = new Window {
            Title="Семейное древо — поиск, поколения, мини-карта и масштабирование", Width=1320, Height=860, MinWidth=820, MinHeight=580,
            Owner=this, Background=new SolidColorBrush(Color.FromRgb(248,239,218)),
            Content=layout
        };
        treeWindow.Loaded += (_,__) => UpdateMiniMap();
        treeWindow.ShowDialog();
    }

    private static IEnumerable<TextBlock> FindTextBlocks(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is TextBlock text) yield return text;
            foreach (var nested in FindTextBlocks(child)) yield return nested;
        }
    }

    private void ShowPersonTimeline(Person person)
    {
        var entries = new List<(string Date, string Label, string Detail)>();
        if (!string.IsNullOrWhiteSpace(person.BirthDate))
            entries.Add((person.BirthDate!, "🌱 Рождение", person.BirthPlace ?? "Место не указано"));
        if (!string.IsNullOrWhiteSpace(person.Notes))
            entries.Add(("Воспоминания", "📜 Биография", person.Notes!));
        if (!string.IsNullOrWhiteSpace(person.DeathDate))
            entries.Add((person.DeathDate!, "🕯 Память", person.DeathPlace ?? "Место не указано"));
        if (entries.Count == 0)
        {
            MessageBox.Show("В карточке пока нет дат или биографических сведений для хронологии.", "Хронология жизни",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(new TextBlock { Text = person.FullName, FontSize = 22, FontWeight = FontWeights.Bold, Foreground = BrushFrom("#FF476B56"), Margin = new Thickness(0,0,0,12) });
        foreach (var item in entries)
        {
            var row = new Border { BorderBrush = BrushFrom("#FFB18B55"), BorderThickness = new Thickness(0,0,0,1), Padding = new Thickness(0,10,0,10), Child = new StackPanel() };
            ((StackPanel)row.Child).Children.Add(new TextBlock { Text = item.Date + "  ·  " + item.Label, FontWeight = FontWeights.Bold, FontSize = 14 });
            ((StackPanel)row.Child).Children.Add(new TextBlock { Text = item.Detail, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,5,0,0) });
            panel.Children.Add(row);
        }
        var window = new Window { Title = "Хронология жизни — " + person.FullName, Width = 560, Height = 520, MinWidth = 420, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = BrushFrom("#FFF7F3E9"), Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
        window.ShowDialog();
    }

    private Person? ChoosePerson(List<Person> people, string title)
    {
        if (people.Count == 0) return null;
        var dialog = new Window { Title = title, Width = 420, Height = 170, Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            Background = new SolidColorBrush(Color.FromRgb(248,239,218)) };
        var combo = new ComboBox { ItemsSource = people, DisplayMemberPath = "FullName", Margin = new Thickness(12), MinWidth = 360 };
        combo.SelectedIndex = 0;
        var ok = new Button { Content = "Добавить связь", Width = 130, Margin = new Thickness(12), IsDefault = true };
        var cancel = new Button { Content = "Отмена", Width = 90, Margin = new Thickness(4), IsCancel = true };
        Person? selected = null;
        ok.Click += (_, __) => { selected = combo.SelectedItem as Person; dialog.DialogResult = selected != null; };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok); buttons.Children.Add(cancel);
        var panel = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons); panel.Children.Add(combo);
        dialog.Content = panel;
        return dialog.ShowDialog() == true ? selected : null;
    }

    private long? ChooseRelationship(List<Relationship> links, Dictionary<long, Person> people)
    {
        var options = links.Select(r => new
        {
            r.Id,
            Label = $"{(r.RelationType == "родитель" ? "Родитель → ребёнок" : r.RelationType)}: " +
                    $"{people.GetValueOrDefault(r.PersonId)?.FullName ?? "?"} — {people.GetValueOrDefault(r.RelatedPersonId)?.FullName ?? "?"}"
        }).ToList();
        var dialog = new Window { Title = "Выбери связь для удаления", Width = 560, Height = 180, Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            Background = new SolidColorBrush(Color.FromRgb(248,239,218)) };
        var combo = new ComboBox { ItemsSource = options, DisplayMemberPath = "Label", Margin = new Thickness(12), MinWidth = 500 };
        combo.SelectedIndex = 0;
        long? selected = null;
        var ok = new Button { Content = "Удалить связь", Width = 120, Margin = new Thickness(12), IsDefault = true };
        var cancel = new Button { Content = "Отмена", Width = 90, Margin = new Thickness(4), IsCancel = true };
        ok.Click += (_, __) => { if (combo.SelectedItem != null) { selected = (long)combo.SelectedItem.GetType().GetProperty("Id")!.GetValue(combo.SelectedItem)!; dialog.DialogResult = true; } };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok); buttons.Children.Add(cancel);
        var panel = new DockPanel(); DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons); panel.Children.Add(combo);
        dialog.Content = panel;
        return dialog.ShowDialog() == true ? selected : null;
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