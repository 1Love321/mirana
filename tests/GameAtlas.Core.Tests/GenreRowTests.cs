using GameAtlas.Core.Details;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;

namespace GameAtlas.Core.Tests;

/// <summary>#383: the Library's genre row. #448: the game menu.</summary>
public class GenreRowTests
{
    private static Game G(string id, params int[] tags) => new()
    {
        Id = id, Store = StoreId.Steam, StoreGameId = id, Title = id, Launch = new UriLaunch("x:"), Install = InstallState.Installed, Tags = tags,
    };

    private static IReadOnlyList<int> Of(Game g) => GameGenres.Of(g.Tags);

    [Fact]
    public void All_genres_comes_first_then_the_ones_with_most_games()
    {
        Game[] games = [G("a", GameGenres.Rpg, GameGenres.Action), G("b", GameGenres.Rpg), G("c", 113), G("d")];
        var row = GenreRow.Items(games, Of);
        Assert.Equal(["All genres", "RPG", "Action"], row.Select(g => g.Name)); // 113 isn't a genre
        Assert.Equal([4, 2, 1], row.Select(g => g.Count));
        Assert.Equal(["a", "b"], GenreRow.Narrow(games, GameGenres.Rpg, Of).Select(g => g.Id));
        Assert.Equal(4, GenreRow.Narrow(games, null, Of).Count);
    }

    [Fact]
    public void The_row_never_has_more_than_eleven_icons_and_fits_beside_the_clock()
    {
        var all = Enumerable.Range(0, 60000).Where(t => GameGenres.Name(t) is not null).ToArray();
        Assert.True(all.Length > GenreRow.Most);
        Assert.Equal(GenreRow.Most, GenreRow.Items([G("a", all)], Of).Count);
        Assert.True(PageSides.Left + GenreRow.Most * (GenreRow.Size + GenreRow.Gap) < 1200);
        Assert.True(GenreRow.Top + GenreRow.Size < GenreRow.GridTop);
    }

    [Fact]
    public void The_heading_names_the_category_only_when_it_is_not_All_games()
    {
        var items = LibraryRail.Items([G("a", GameGenres.Rpg)], [], []);
        var rpg = new GenreItem(GameGenres.Rpg, "RPG", 1);
        Assert.Equal("RPG", GenreRow.Heading(items[0], rpg));
        Assert.Equal("Installed · All genres", GenreRow.Heading(items[1], GenreRow.All));
    }

    [Fact]
    public void The_game_menu_follows_the_game()
    {
        var settings = new GameAtlasSettings();
        var game = G("a");
        Assert.Equal(["Play", "Add to favourites", "Add to collection", "Hide from Home", "Uninstall"], GameMenu.Rows(game, settings).Select(r => r.Label));
        Assert.True(GameMenu.Rows(game, settings)[^1].StartsGroup);
        var on = settings with { Favourites = ["a"], HiddenFromHome = ["a"] };
        Assert.Equal(["Install", "Remove from favourites", "Add to collection", "Show on Home"],
            GameMenu.Rows(game with { Install = InstallState.NotInstalled }, on).Select(r => r.Label));
        Assert.DoesNotContain(GameMenu.Rows(game with { Other = new GameAtlas.Core.OtherPlatforms.OtherGame { LauncherId = "l", Platform = "PS1", ProgramName = "R", ProgramPath = "r.exe", Discs = ["f"] } }, settings), r => r.Action == GameMenuAction.Uninstall);
    }

    [Theory]
    [InlineData(InstallState.Installed, null, null)]
    [InlineData(InstallState.NotInstalled, null, "Not installed")]
    [InlineData(InstallState.UpdateAvailable, null, "Update available")]
    [InlineData(InstallState.Updating, 0.62, "Updating 62%")]
    [InlineData(InstallState.Installing, null, "Installing")]
    public void A_games_state_has_words(InstallState install, double? progress, string? words) =>
        Assert.Equal(words, GameMenu.State(G("a") with { Install = install, InstallProgress = progress }));
}
