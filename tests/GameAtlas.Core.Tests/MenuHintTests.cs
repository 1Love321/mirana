namespace GameAtlas.Core.Tests;

/// <summary>
/// #448: ☰ opens the short menu on a game, so Home, the Library and Search show it in their prompts. Apps has none (X is
/// the app's options), and Menu still opens no drawer (reported on 0.20.594.0).
/// </summary>
public class MenuHintTests
{
    private static string Src(params string[] parts)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "src"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine([dir!, "src", "GameAtlas.App", .. parts]));
    }

    [Theory]
    [InlineData("HomeView.xaml.cs")]
    [InlineData("LibraryView.xaml.cs")]
    [InlineData("SearchView.cs")]
    public void Pages_of_games_show_the_menu_prompt(string file) => Assert.Contains("(\"☰\", \"Menu\")", Src("Views", file));

    [Fact]
    public void Apps_shows_no_menu_prompt() => Assert.DoesNotContain("\"Menu\")", Src("Views", "AppsView.cs"));

    /// <summary>The Device drawer is gone: View only opens the toast on screen, held (#110), and nothing opens on Menu.</summary>
    [Fact]
    public void View_and_Menu_open_no_drawer()
    {
        var window = Src("MainWindow.xaml.cs");
        Assert.DoesNotContain("GameAction.Menu", window);
        Assert.Single(window.Split('\n'), l => l.Contains("GameAction.View"));
        Assert.DoesNotContain("DrawerLayer", Src("MainWindow.xaml"));
    }
}
