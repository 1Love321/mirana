using System.Text.RegularExpressions;

namespace GameAtlas.Core.Tests;

/// <summary>#449: regular weight only. Headings and the selected item stand out by size, colour and the focus ring.</summary>
public partial class RegularWeightTests
{
    [GeneratedRegex(@"FontWeights\.(?!Normal\b)\w+|FontWeight\s*\{\s*Weight\s*=|FontWeight\s*=\s*""(?!Normal"")|<Bold\b|new Bold\b")]
    private static partial Regex Heavy();

    [Fact]
    public void No_page_dialog_or_message_asks_for_a_heavier_weight()
    {
        var app = Path.Combine(Repo(), "src", "GameAtlas.App");
        var found = Directory.EnumerateFiles(app, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".xaml", StringComparison.Ordinal))
            .Where(f => !Path.GetRelativePath(app, f).Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj"))
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (File: Path.GetRelativePath(app, f), Line: i + 1, Text: line)))
            .Where(l => Heavy().IsMatch(l.Text))
            .Select(l => $"{l.File}:{l.Line}")
            .ToList();
        Assert.Empty(found);
    }

    private static string Repo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "GameAtlas.App"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("The repository's root");
    }
}
