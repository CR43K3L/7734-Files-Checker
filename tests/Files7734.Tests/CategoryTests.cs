using Files7734;
using Xunit;

namespace Files7734.Tests;

public class CategoryTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("7734-cat-").FullName;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (Exception) { } }

    private void Put(string rel, int size)
    {
        string f = Path.Combine(_dir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllBytes(f, new byte[size]);
    }

    [Fact]
    public void SortsByFolderThenExtension()
    {
        Put(Path.Combine("Jeux", "GTA", "x.rpf"), 5000);
        Put(Path.Combine("Jeux", "GTA", "intro.mp4"), 1000); // dans le dossier d'un jeu : compte comme Jeux
        Put(Path.Combine("Videos", "clip.mp4"), 3000);
        Put(Path.Combine("Docs", "cv.pdf"), 200);
        Put("truc.xyz", 10);

        var root = DirectoryWalkScanner.Scan(_dir);
        var gta = root.Children!.Single(c => c.Name == "Jeux").Children!.Single();
        var cat = new FileCategorizer(new Dictionary<FsNode, FileCategory> { [gta] = FileCategory.Games });
        var totals = cat.Totals(root).ToDictionary(t => t.Category);

        Assert.Equal(6000, totals[FileCategory.Games].Size);
        Assert.Equal(3000, totals[FileCategory.Videos].Size);
        Assert.Equal(200, totals[FileCategory.Documents].Size);
        Assert.Equal(10, totals[FileCategory.Other].Size);
        Assert.Equal(FileCategory.Games, cat.Totals(root)[0].Category);

        var videos = cat.Largest(root, FileCategory.Videos, 10);
        Assert.Equal("clip.mp4", Assert.Single(videos).Name);
        Assert.Equal(2, cat.Largest(root, FileCategory.Games, 10).Count);
    }
}
