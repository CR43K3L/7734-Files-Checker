namespace Files7734;

public enum FileCategory { Games, Apps, Documents, Videos, Images, Music, Archives, System, Other }

public sealed record CategoryStat(FileCategory Category, long Size, long FileCount);

/// <summary>
/// Range chaque fichier dans une grande catégorie (jeux, applications, documents, vidéos…).
/// Les dossiers connus (jeux installés, Program Files, Windows) l'emportent sur l'extension.
/// </summary>
public sealed class FileCategorizer
{
    public static string Label(FileCategory c) => c switch
    {
        FileCategory.Games => "Jeux",
        FileCategory.Apps => "Applications",
        FileCategory.Documents => "Documents",
        FileCategory.Videos => "Clips et vidéos",
        FileCategory.Images => "Images",
        FileCategory.Music => "Musique",
        FileCategory.Archives => "Archives et installateurs",
        FileCategory.System => "Système Windows",
        _ => "Autres",
    };

    public static uint Color(FileCategory c) => c switch
    {
        FileCategory.Games => 0xFFFF375Fu,
        FileCategory.Apps => 0xFF0A84FFu,
        FileCategory.Documents => 0xFFFFD60Au,
        FileCategory.Videos => 0xFFBF5AF2u,
        FileCategory.Images => 0xFF32D74Bu,
        FileCategory.Music => 0xFFFF9F0Au,
        FileCategory.Archives => 0xFF64D2FFu,
        FileCategory.System => 0xFF8E8E93u,
        _ => 0xFF636366u,
    };

    private static readonly Dictionary<string, FileCategory> ByExt = new(StringComparer.OrdinalIgnoreCase);

    static FileCategorizer()
    {
        void Add(FileCategory c, string list) { foreach (var e in list.Split(' ')) ByExt["." + e] = c; }
        Add(FileCategory.Documents, "pdf doc docx docm xls xlsx xlsm ppt pptx odt ods odp txt rtf csv md epub pages numbers key one");
        Add(FileCategory.Videos, "mp4 mkv mov avi webm wmv flv m4v ts m2ts mpg mpeg 3gp");
        Add(FileCategory.Images, "jpg jpeg png gif bmp webp heic heif tif tiff raw cr2 cr3 nef arw dng psd svg ico jxr");
        Add(FileCategory.Music, "mp3 flac wav ogg m4a aac wma opus aiff");
        Add(FileCategory.Archives, "zip rar 7z iso tar gz bz2 xz cab msi img vhd vhdx");
        Add(FileCategory.Apps, "exe dll sys msix appx");
    }

    private readonly Dictionary<FsNode, FileCategory> _roots;

    /// <param name="roots">Dossiers dont tout le contenu appartient à une catégorie (ex. dossier d'un jeu → Jeux).</param>
    public FileCategorizer(Dictionary<FsNode, FileCategory> roots) { _roots = roots; }

    public static FileCategory ByExtension(string extension) =>
        ByExt.TryGetValue(extension, out var c) ? c : FileCategory.Other;

    /// <summary>Catégorie d'un fichier (remonte ses dossiers parents).</summary>
    public FileCategory Of(FsNode file)
    {
        for (var p = file.IsDirectory ? file : file.Parent; p != null; p = p.Parent)
            if (_roots.TryGetValue(p, out var c)) return c;
        if (IsSystemFile(file)) return FileCategory.System;
        return ByExtension(file.Extension);
    }

    private static bool IsSystemFile(FsNode f) =>
        f.Parent?.Parent == null && (f.Name.Equals("pagefile.sys", StringComparison.OrdinalIgnoreCase) || f.Name.Equals("hiberfil.sys", StringComparison.OrdinalIgnoreCase)
                                     || f.Name.Equals("swapfile.sys", StringComparison.OrdinalIgnoreCase) || f.Name.StartsWith('$'));

    /// <summary>Taille et nombre de fichiers par catégorie (les catégories vides sont omises), du plus gros au plus petit.</summary>
    public List<CategoryStat> Totals(FsNode root)
    {
        var size = new long[9];
        var count = new long[9];
        var stack = new Stack<(FsNode Node, FileCategory? Inherited)>();
        stack.Push((root, InheritedAt(root)));
        while (stack.Count > 0)
        {
            var (n, inherited) = stack.Pop();
            var here = _roots.TryGetValue(n, out var c) ? c : inherited;
            if (n.IsDirectory)
            {
                if (n.Children != null) foreach (var ch in n.Children) stack.Push((ch, here));
                continue;
            }
            var cat = here ?? (IsSystemFile(n) ? FileCategory.System : ByExtension(n.Extension));
            size[(int)cat] += n.Size;
            count[(int)cat]++;
        }
        return Enumerable.Range(0, 9).Where(i => count[i] > 0).Select(i => new CategoryStat((FileCategory)i, size[i], count[i]))
            .OrderByDescending(s => s.Size).ToList();
    }

    private FileCategory? InheritedAt(FsNode node)
    {
        for (var p = node.Parent; p != null; p = p.Parent)
            if (_roots.TryGetValue(p, out var c)) return c;
        return null;
    }

    /// <summary>Les plus gros fichiers d'une catégorie.</summary>
    public List<FsNode> Largest(FsNode root, FileCategory category, int max)
    {
        var heap = new PriorityQueue<FsNode, long>();
        var stack = new Stack<(FsNode Node, FileCategory? Inherited)>();
        stack.Push((root, InheritedAt(root)));
        while (stack.Count > 0)
        {
            var (n, inherited) = stack.Pop();
            var here = _roots.TryGetValue(n, out var c) ? c : inherited;
            if (n.IsDirectory)
            {
                // Un dossier rangé dans une autre catégorie ne contient rien de celle-ci.
                if (here != null && here != category) continue;
                if (n.Children != null) foreach (var ch in n.Children) stack.Push((ch, here));
                continue;
            }
            var cat = here ?? (IsSystemFile(n) ? FileCategory.System : ByExtension(n.Extension));
            if (cat != category) continue;
            heap.Enqueue(n, n.Size);
            if (heap.Count > max) heap.Dequeue();
        }
        var result = new List<FsNode>(heap.Count);
        while (heap.Count > 0) result.Add(heap.Dequeue());
        result.Reverse();
        return result;
    }
}
