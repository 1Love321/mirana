using GameAtlas.Core.Models;
using G = GameAtlas.Core.Details.GameGenres;

namespace GameAtlas.Core.Demo;

/// <summary>
/// A fixed library for screenshots (the app's <c>--demo</c> launch argument, used by CI): well-known Steam games
/// with their public store artwork, so the home screen looks the way it does with a real library.
/// Nothing is installed, scanned or saved.
/// </summary>
public static class DemoLibrary
{
    private static readonly (string Id, string Title, int Hours, int DaysAgo)[] Games =
    [
        ("1145360", "Hades", 64, 0),
        ("1245620", "ELDEN RING", 112, 1),
        ("367520", "Hollow Knight", 41, 2),
        ("504230", "Celeste", 23, 4),
        ("413150", "Stardew Valley", 150, 6),
        ("620", "Portal 2", 18, 9),
        ("1091500", "Cyberpunk 2077", 73, 12),
        ("1794680", "Vampire Survivors", 30, 15),
    ];

    /// <summary>Owned but not installed (#27), so the Library's "Not installed" tiles and install hand-off show.</summary>
    private static readonly (string Id, string Title)[] Owned = [("105600", "Terraria"), ("220", "Half-Life 2")];

    /// <summary>#383: Steam's genre tags of these games, so the Library's genre row shows.</summary>
    private static int[]? Tags(string id) => id switch
    {
        "1145360" => [G.ActionRoguelike, G.Roguelike, G.Action, G.Rpg],
        "1245620" => [G.Rpg, G.ActionRpg, G.Action],
        "367520" => [G.Platformer, G.Adventure, G.Action],
        "504230" => [G.Platformer, G.Adventure],
        "413150" => [G.Simulation, G.Rpg, G.Casual],
        "620" => [G.Puzzle, G.Shooter, G.Adventure],
        "1091500" => [G.Rpg, G.Shooter, G.Action],
        "1794680" => [G.ActionRoguelike, G.Casual, G.Roguelike],
        "105600" => [G.Survival, G.Adventure, G.Platformer],
        "220" => [G.Shooter, G.Action, G.Adventure],
        _ => null,
    };

    /// <summary>Steam "Application" types (#73): they go to the Apps tab, not Home or the Library.</summary>
    private static readonly (string Id, string Title)[] Apps = [("431960", "Wallpaper Engine"), ("1905180", "OBS Studio")];

    /// <param name="testTiles">
    /// The two GOG test games (no artwork, art that doesn't load). Off for the store listing's screenshots (--demo-store).
    /// </param>
    public static GameLibrary Create(DateTimeOffset now, bool testTiles = true) => new()
    {
        SyncedAt = now,
        Games = Games.Select(g => new Game
        {
            Id = $"steam:{g.Id}",
            Store = StoreId.Steam,
            StoreGameId = g.Id,
            Title = g.Title,
            Launch = new UriLaunch($"steam://rungameid/{g.Id}"),
            Art = Art(g.Id),
            DefaultArt = Art(g.Id),
            Tags = Tags(g.Id),
            PlaytimeMinutes = g.Hours * 60,
            // A couple of store states, so the tile badges (#21) show in screenshots.
            Install = g.Id switch { "620" => InstallState.Updating, "1091500" => InstallState.UpdateAvailable, _ => InstallState.Installed },
            InstallProgress = g.Id == "620" ? 0.62 : null,
            LastPlayed = now.AddDays(-g.DaysAgo).AddHours(-3),
        }).Concat(Owned.Select(g => new Game
        {
            Id = $"steam:{g.Id}",
            Store = StoreId.Steam,
            StoreGameId = g.Id,
            Title = g.Title,
            Launch = new UriLaunch($"steam://install/{g.Id}"),
            Art = Art(g.Id),
            DefaultArt = Art(g.Id),
            Install = InstallState.NotInstalled,
            Tags = Tags(g.Id),
        })).Append(new Game
        {
            // Owned, not installed and without any artwork (#34): the fallback tile with a status badge.
            Id = "xbox:demo-no-art",
            Store = StoreId.Xbox,
            StoreGameId = "demo-no-art",
            Title = "A Game With No Artwork Yet",
            Launch = new UriLaunch("ms-windows-store://home"),
            Install = InstallState.NotInstalled,
        }).Append(new Game
        {
            // Installed, with a poster address that doesn't load (#109): the tile must fall back to the title.
            Id = "xbox:demo-broken-art",
            Store = StoreId.Xbox,
            StoreGameId = "demo-broken-art",
            Title = "Broken Poster Test",
            Launch = new UriLaunch("ms-windows-store://home"),
            Art = new GameArt(Cover: "https://cdn.cloudflare.steamstatic.com/steam/apps/0/library_600x900.jpg"),
            Install = InstallState.Installed,
        }).Where(g => testTiles || g.Store != StoreId.Xbox).Concat(Apps.Select(a => new Game
        {
            Id = $"steam:{a.Id}",
            Store = StoreId.Steam,
            StoreGameId = a.Id,
            Kind = GameKind.App,
            Title = a.Title,
            Launch = new UriLaunch($"steam://rungameid/{a.Id}"),
            Art = Art(a.Id),
            DefaultArt = Art(a.Id),
            Install = InstallState.Installed,
        })).ToList(),
        Results = [new StoreSyncResult(StoreId.Steam, true, Games.Length)],
        Accounts = Services.LibraryService.Accounts(
        [
            new StoreAccount(StoreId.Steam, AccountState.Connected, "Player One", Games.Length + Owned.Length),
        ]),
    };

    /// <summary>#460: three games installed; the others were never played and aren't installed.</summary>
    public static IReadOnlyList<Game> Few(IReadOnlyList<Game> games) =>
        [.. games.Select((g, i) => i < 3 || g.Kind == GameKind.App ? g : g with { Install = InstallState.NotInstalled, InstallProgress = null, PlaytimeMinutes = null, LastPlayed = null })];

    private static GameArt Art(string appId)
    {
        var root = $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}";
        return new GameArt(Cover: $"{root}/library_600x900.jpg", Hero: $"{root}/library_hero.jpg", Logo: $"{root}/logo.png");
    }
}
