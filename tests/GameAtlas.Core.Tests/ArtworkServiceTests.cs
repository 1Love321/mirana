using GameAtlas.Core.Art;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Tests;

/// <summary>#466/#468: artwork comes from the game's own store; what was looked up or chosen before stays.</summary>
public class ArtworkServiceTests
{
    private static Game G(string id, GameArt? art = null, InstallState install = InstallState.Installed) => new()
    {
        Id = id, Store = id.StartsWith("xbox") ? StoreId.Xbox : StoreId.Steam, StoreGameId = id.Split(':')[1], Title = id, Launch = new UriLaunch("x:"),
        Install = install, Art = art ?? new(),
    };

    private static (ArtworkService Service, FakeHttp Http, ArtStore Store, ArtCache Cache) Create(TempDir t, Func<Game, GameArt?>? fromStore = null)
    {
        var http = new FakeHttp { Respond = _ => FakeHttp.Bytes("jpg") };
        var store = new ArtStore(Path.Combine(t.Path, "art-overrides.json"), Path.Combine(t.Path, "art-auto.json"));
        var cache = new ArtCache(new HttpClient(http), Path.Combine(t.Path, "art"));
        return (new ArtworkService(cache, store, fromStore), http, store, cache);
    }

    private static string Image(TempDir t, string name) => t.Write("art/" + name, "png");

    private static void SavedLookup(TempDir t, string id, string cover, string hero) =>
        t.Write("art-auto.json", $$"""{ "{{id}}": { "art": { "cover": {{J(cover)}}, "hero": {{J(hero)}} }, "checkedAt": "2026-12-01T00:00:00Z" } }""");

    private static string J(string s) => System.Text.Json.JsonSerializer.Serialize(s);

    [Fact]
    public async Task Saved_looked_up_art_fills_only_what_the_store_does_not_have_and_nothing_is_asked()
    {
        using var t = new TempDir();
        SavedLookup(t, "steam:1", Image(t, "auto-cover.png"), Image(t, "auto-hero.png"));
        var (service, http, _, _) = Create(t);

        var game = (await service.ApplyKnownAsync([G("steam:1", new GameArt(Cover: "store-cover"))], default))[0];

        Assert.Equal("store-cover", game.Art.Cover);
        Assert.EndsWith("auto-hero.png", game.Art.Hero);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task An_Xbox_games_poster_and_background_come_from_the_catalogue()
    {
        using var t = new TempDir();
        var (service, _, _, _) = Create(t, g => g.Id == "xbox:halo" ? new GameArt("https://store/poster", "https://store/hero") : null);

        var games = await service.ApplyKnownAsync([G("xbox:halo", new GameArt("app-icon", "splash")), G("xbox:other", new GameArt("app-icon"))], default);

        Assert.Equal(("https://store/poster", "https://store/hero"), (games[0].Art.Cover, games[0].Art.Hero));
        Assert.Equal("app-icon", games[1].Art.Cover); // no answer yet: what the package has
    }

    [Fact]
    public async Task A_chosen_cover_stays_over_everything_until_the_player_resets_it()
    {
        using var t = new TempDir();
        var (service, _, store, _) = Create(t, _ => new GameArt("https://store/poster"));
        var mine = Image(t, "mine.png");
        await store.SetOverrideAsync("xbox:halo", ArtKind.Cover, mine);

        var game = (await service.ApplyKnownAsync([G("xbox:halo", new GameArt("app-icon"))], default))[0];
        Assert.Equal(mine, game.Art.Cover);
        Assert.Equal("https://store/poster", game.DefaultArt!.Cover);
        Assert.True(await service.HasOverrideAsync("xbox:halo"));
        Assert.True(await service.HasOverrideAsync("xbox:halo", ArtKind.Cover));
        Assert.False(await service.HasOverrideAsync("xbox:halo", ArtKind.Hero));

        var reset = await service.ResetAsync(game, ArtKind.Cover);
        Assert.Equal("https://store/poster", reset.Art.Cover);
        Assert.False(await service.HasOverrideAsync("xbox:halo"));
    }

    [Fact]
    public async Task Store_art_is_saved_on_this_pc_once()
    {
        using var t = new TempDir();
        var (service, http, _, cache) = Create(t);
        var art = new GameArt(Cover: "https://cdn.example/poster.jpg", Hero: "https://cdn.example/hero.jpg");

        var saved = await service.SaveStoreArtAsync([G("steam:1", art), G("steam:2",
            new GameArt(Cover: "https://cdn.example/b.jpg", Hero: "https://cdn.example/b-hero.jpg"), InstallState.NotInstalled),
            G("steam:3", new GameArt(Cover: "https://cdn2.steamgriddb.com/grid/a.png"))], default);

        Assert.Equal(3, saved); // both posters, and the installed game's background only
        Assert.True(File.Exists(cache.PathFor("https://cdn.example/poster.jpg")));
        Assert.DoesNotContain(http.Requests, r => r.RequestUri!.Host.Contains("steamgriddb"));
        Assert.Equal(0, await service.SaveStoreArtAsync([G("steam:1", art)], default)); // already saved
    }

    [Fact]
    public async Task Clearing_keeps_what_cannot_be_fetched_again()
    {
        using var t = new TempDir();
        var auto = Image(t, "auto-cover.png");
        SavedLookup(t, "steam:1", auto, Image(t, "auto-hero.png"));
        var mine = Image(t, "mine.png");
        var storeFile = Image(t, "from-the-store.jpg");
        var (service, _, store, _) = Create(t);
        await store.SetOverrideAsync("steam:1", ArtKind.Logo, mine);

        Assert.Equal(1, await service.ClearSavedAsync());

        Assert.False(File.Exists(storeFile));
        Assert.True(File.Exists(mine));
        Assert.True(File.Exists(auto));
        Assert.Single(await store.AutoAsync());
    }
}
