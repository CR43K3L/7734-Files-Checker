using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Files7734.App;

/// <summary>Page « Par catégories » : la place prise par les jeux, applications, clips, documents… du disque analysé.</summary>
public partial class MainWindow
{
    private bool _catsDirty = true;
    private FileCategory? _catSelected;
    private FileCategorizer? _categorizer;
    private List<CategoryStat> _catStats = new();
    private int _catsVersion;

    /// <summary>Dossiers rangés d'office dans une catégorie : jeux installés, Program Files, Windows.</summary>
    private Dictionary<FsNode, FileCategory> CategoryRoots(IEnumerable<GameInfo> games)
    {
        var roots = new Dictionary<FsNode, FileCategory>();
        void Add(string? path, FileCategory c)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (FindInResult(path) is FsNode n && n.IsDirectory) roots.TryAdd(n, c);
        }
        // Les jeux d'abord : un jeu installé dans Program Files reste un jeu.
        foreach (var g in games) Add(g.InstallPath, FileCategory.Games);
        Add(GtaDir(), FileCategory.Games);
        Add(FiveMApp, FileCategory.Games);
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), FileCategory.Apps);
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), FileCategory.Apps);
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"), FileCategory.Apps);
        Add(Environment.GetFolderPath(Environment.SpecialFolder.Windows), FileCategory.System);
        return roots;
    }

    private async void LoadCategories()
    {
        _catsDirty = false;
        if (_result == null || _result.Root.IsVirtual)
        {
            CatsHint.Text = "Analyse d'abord un disque (page Analyse) pour voir la place prise par tes jeux, applications, clips, documents…";
            return;
        }
        int version = ++_catsVersion;
        var root = _result.Root;
        CatsHint.Text = "Classement des fichiers…";
        var games = _games?.Select(g => g.Game).ToList() ?? await Task.Run(GameDetector.Detect);
        var roots = CategoryRoots(games);
        var categorizer = new FileCategorizer(roots);
        var stats = await Task.Run(() => categorizer.Totals(root));
        if (version != _catsVersion) return;
        _categorizer = categorizer;
        _catStats = stats;
        long total = stats.Sum(s => s.Size);
        CatsHint.Text = $"{ByteSize.Format(total)} analysés dans {root.FullPath}. Les dossiers des jeux installés comptent en entier dans Jeux, même leurs vidéos. Clique sur une catégorie pour voir ses plus gros fichiers.";

        CatsBar.Children.Clear();
        CatsBar.ColumnDefinitions.Clear();
        foreach (var s in stats)
        {
            CatsBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(s.Size, 1), GridUnitType.Star) });
            var r = new Border { Background = new SolidColorBrush(ToColor(FileCategorizer.Color(s.Category))), ToolTip = $"{FileCategorizer.Label(s.Category)} · {ByteSize.Format(s.Size)}" };
            Grid.SetColumn(r, CatsBar.ColumnDefinitions.Count - 1);
            CatsBar.Children.Add(r);
        }
        if (_catSelected == null || stats.All(s => s.Category != _catSelected)) _catSelected = stats.FirstOrDefault()?.Category;
        BuildCategoryTiles(total);
        ShowCategory();
    }

    private static Color ToColor(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    private void BuildCategoryTiles(long total)
    {
        CatsTiles.Children.Clear();
        foreach (var s in _catStats)
        {
            var cat = s.Category;
            bool on = cat == _catSelected;
            var dot = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(ToColor(FileCategorizer.Color(cat))), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var name = new TextBlock { Text = FileCategorizer.Label(cat), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            head.Children.Add(dot);
            head.Children.Add(name);
            var size = new TextBlock { Text = ByteSize.Format(s.Size), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 0) };
            var detail = new TextBlock { Text = $"{(total > 0 ? (double)s.Size / total : 0):P0} · {Fmt.Count(s.FileCount)} fichiers", FontSize = 12 };
            detail.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            var body = new StackPanel();
            body.Children.Add(head);
            body.Children.Add(size);
            body.Children.Add(detail);
            var tile = new Button
            {
                Style = (Style)FindResource("PlainButton"), Content = body, Width = 170, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(14, 10, 14, 10),
                HorizontalContentAlignment = HorizontalAlignment.Left, BorderThickness = new Thickness(on ? 2 : 1),
            };
            if (on) tile.SetResourceReference(Control.BorderBrushProperty, "AccentBrush");
            tile.Click += (_, _) => { _catSelected = cat; BuildCategoryTiles(total); ShowCategory(); };
            CatsTiles.Children.Add(tile);
        }
    }

    private async void ShowCategory()
    {
        if (_categorizer == null || _result == null || _catSelected is not FileCategory cat) { CatsList.ItemsSource = null; return; }
        var categorizer = _categorizer;
        var root = _result.Root;
        int version = _catsVersion;
        CatsListTitle.Text = $"Les plus gros fichiers : {FileCategorizer.Label(cat)}";
        var files = await Task.Run(() => categorizer.Largest(root, cat, 200));
        if (version != _catsVersion || cat != _catSelected) return;
        CatsList.ItemsSource = files.Select(f => new FileRow(f)).ToList();
        CatsListTitle.Text = files.Count == 0 ? $"Aucun fichier dans {FileCategorizer.Label(cat)}."
            : $"Les {files.Count} plus gros fichiers : {FileCategorizer.Label(cat)} · double-clic pour le voir sur la carte";
    }
}
