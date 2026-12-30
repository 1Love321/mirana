using System.Text;
using GameAtlas.Core.Models;
using GameAtlas.Core.Parsing;
using GameAtlas.Core.Services;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.Tests;

public class VdfTests
{
    [Fact]
    public void ParsesNestedObjectsEscapesAndComments()
    {
        var v = VdfNode.Parse("// header\n\"Root\"\n{\n \"a\" \"1\"\n \"path\" \"C:\\\\Games\"\n \"child\" { \"x\" \"y\" }\n}");
        Assert.Equal("1", v.GetString("root", "a"));
        Assert.Equal(@"C:\Games", v.GetString("ROOT", "path"));
        Assert.Equal("y", v.GetString("Root", "child", "x"));
    }
}

public class SteamTests
{
    [Fact]
    public void ReadsLibraryFoldersInBothFormats()
    {
        Assert.Equal(
            [@"C:\Steam", @"D:\SteamLibrary"],
            SteamScanner.ParseLibraryFolders("\"libraryfolders\" { \"0\" { \"path\" \"C:\\\\Steam\" } \"1\" { \"path\" \"D:\\\\SteamLibrary\" } }"));
        Assert.Equal(
            [@"E:\Games"],
            SteamScanner.ParseLibraryFolders("\"LibraryFolders\" { \"TimeNextStatsReport\" \"1\" \"1\" \"E:\\\\Games\" }"));
    }

    [Fact]
    public async Task ScansInstalledGamesAcrossLibrariesAndSkipsTools()
    {
        using var t = new TempDir();
        var lib2 = System.IO.Path.Combine(t.Path, "Lib2").Replace("\\", "\\\\");
        t.Write("Steam/steamapps/libraryfolders.vdf", $"\"libraryfolders\" {{ \"1\" {{ \"path\" \"{lib2}\" }} }}");
        t.Write("Steam/steamapps/appmanifest_620.acf",
            "\"AppState\" { \"appid\" \"620\" \"name\" \"Portal 2\" \"StateFlags\" \"4\" \"installdir\" \"Portal 2\" \"LastPlayed\" \"1700000000\" }");
        t.Write("Steam/steamapps/appmanifest_228980.acf",
            "\"AppState\" { \"appid\" \"228980\" \"name\" \"Steamworks Common Redistributables\" \"StateFlags\" \"4\" }");
        t.Write("Lib2/steamapps/appmanifest_400.acf",
            "\"AppState\" { \"appid\" \"400\" \"name\" \"Portal\" \"StateFlags\" \"4\" \"installdir\" \"Portal\" }");
        t.Write("Lib2/steamapps/appmanifest_500.acf",
            "\"AppState\" { \"appid\" \"500\" \"name\" \"Downloading\" \"StateFlags\" \"1026\" }");
        t.Touch("Steam/appcache/librarycache/620/abc123/library_600x900.jpg");

        var games = await new SteamScanner(new FakeRegistry(), System.IO.Path.Combine(t.Path, "Steam")).ScanAsync();

        // #237: a first install in progress is listed too, marked as installing.
        Assert.Equal(["Downloading", "Portal", "Portal 2"], games.Select(g => g.Title).Order());
        Assert.Equal(InstallState.Installing, games.Single(g => g.Title == "Downloading").Install);
        games = games.Where(g => g.Title != "Downloading").ToList(); // the rest as before, in scan order
        var portal2 = games[0];
        Assert.Equal(new UriLaunch("steam://rungameid/620"), portal2.Launch);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000000), portal2.LastPlayed);
        Assert.EndsWith(System.IO.Path.Combine("abc123", "library_600x900.jpg"), portal2.Art.Cover);
        Assert.StartsWith("https://", games[1].Art.Cover); // CDN fallback
    }

    [Fact]
    public async Task ThrowsNotInstalledWithoutSteam()
    {
        await Assert.ThrowsAsync<StoreNotInstalledException>(
            () => new SteamScanner(new FakeRegistry(), "/nonexistent-steam").ScanAsync());
    }
}

public class XboxTests
{
    [Fact]
    public void ComputesMicrosoftPublisherId()
    {
        // Every first-party Microsoft package family ends in _8wekyb3d8bbwe.
        Assert.Equal("8wekyb3d8bbwe",
            PackageFamily.PublisherId("CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US"));
    }

    [Fact]
    public void ParsesGamingRootFile()
    {
        var bytes = Encoding.ASCII.GetBytes("RGBX").Concat(new byte[] { 1, 0, 0, 0 })
            .Concat(Encoding.Unicode.GetBytes("XboxGames\0")).ToArray();
        Assert.Equal(["XboxGames"], XboxScanner.ParseGamingRoot(bytes));
        Assert.Empty(XboxScanner.ParseGamingRoot(Encoding.ASCII.GetBytes("nope")));
    }

    [Fact]
    public async Task ReadsGameFromGamingFolder()
    {
        using var t = new TempDir();
        t.Write("XboxGames/Forza Horizon 5/Content/appxmanifest.xml", """
            <Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
                     xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10">
              <Identity Name="Microsoft.624F8B84B80" Publisher="CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US" Version="1.0.0.0" />
              <Properties><DisplayName>ms-resource:AppDisplayName</DisplayName></Properties>
              <Applications>
                <Application Id="Game"><uap:VisualElements DisplayName="ms-resource:x" Square150x150Logo="Assets\Logo.png" /></Application>
              </Applications>
            </Package>
            """);
        t.Write("XboxGames/Forza Horizon 5/Content/MicrosoftGame.config", """
            <Game configVersion="1"><ShellVisuals DefaultDisplayName="Forza Horizon 5" Square480x480Logo="GraphicsLogo.png" StoreLogo="GraphicsLogo.png" SplashScreenImage="Splash.png" /></Game>
            """);
        t.Touch("XboxGames/Forza Horizon 5/Content/GraphicsLogo.scale-100.png");
        t.Touch("XboxGames/Forza Horizon 5/Content/GraphicsLogo.scale-200.png");
        t.Touch("XboxGames/NotAGame/readme.txt");

        var games = await new XboxScanner([System.IO.Path.Combine(t.Path, "XboxGames")]).ScanAsync();

        var g = Assert.Single(games);
        Assert.Equal("Forza Horizon 5", g.Title);
        Assert.Equal(new AppxLaunch("Microsoft.624F8B84B80_8wekyb3d8bbwe!Game"), g.Launch);
        Assert.EndsWith("GraphicsLogo.scale-200.png", g.Art.Cover);
        Assert.Null(g.Art.Hero); // Splash.png doesn't exist on disk
        Assert.Null(g.Art.Logo); // #330: the package's StoreLogo is a store tile, never the logo
    }

    [Fact]
    public void A_cover_in_the_logo_slot_is_not_a_logo() // #330
    {
        Assert.Null(new GameArt(Cover: "c.png", Logo: "c.png").TitleLogo);
        Assert.Null(new GameArt(Square: "s.png", Logo: "s.png").TitleLogo);
        Assert.Equal("logo.png", new GameArt(Cover: "c.png", Logo: "logo.png").TitleLogo);
    }
}

public class LibraryServiceTests
{
    private sealed class FakeScanner(StoreId store, Func<IReadOnlyList<Game>> scan) : IStoreScanner
    {
        public StoreId Store => store;
        public Task<IReadOnlyList<Game>> ScanAsync(CancellationToken ct = default) => Task.Run(scan, ct);
    }

    private static Game G(string id, string title, DateTimeOffset? played = null) => new()
    {
        Id = id, Store = StoreId.Steam, StoreGameId = id, Title = title, Launch = new UriLaunch("x:"), LastPlayed = played,
    };

    [Fact]
    public async Task SyncIsolatesStoreFailuresAndPersists()
    {
        using var t = new TempDir();
        var cache = System.IO.Path.Combine(t.Path, "library.json");
        IStoreScanner[] scanners =
        [
            new FakeScanner(StoreId.Steam, () => [G("steam:1", "b"), G("steam:2", "a", DateTimeOffset.UnixEpoch.AddDays(1))]),
            new FakeScanner(StoreId.Xbox, () => throw new InvalidOperationException("boom")),
            new FakeScanner(StoreId.Other, () => throw new StoreNotInstalledException(StoreId.Other)),
            new FakeScanner(StoreId.Gog, () => throw new Exception("disabled; never called")),
        ];
        var settings = new GameAtlasSettings();
        settings.EnabledStores[StoreId.Gog] = false;

        var lib = await new LibraryService(cache, scanners).SyncAsync(settings);

        Assert.Equal(["a", "b"], lib.Games.Select(g => g.Title)); // played first
        Assert.Equal(3, lib.Results.Count);
        Assert.Contains(lib.Results, r => r is { Store: StoreId.Xbox, Ok: false, Error: "boom" });

        // Reload from disk, including the polymorphic launch target.
        var reloaded = await new LibraryService(cache, []).LoadAsync();
        Assert.Equal(lib.Games, reloaded.Games);
    }

    private static Game X(string id, string dir) => new()
    {
        Id = id, Store = StoreId.Xbox, StoreGameId = id, Title = id, Launch = new UriLaunch("x:"), Install = InstallState.Installed, InstallDir = dir,
    };

    [Fact]
    public async Task Xbox_games_stay_when_a_scan_misses_them_and_go_when_their_folder_does() // #329
    {
        using var t = new TempDir();
        var cache = System.IO.Path.Combine(t.Path, "library.json");
        var there = new HashSet<string> { @"D:\XboxGames\Halo\Content", @"D:\XboxGames\Forza\Content" };
        IReadOnlyList<Game> scan = [X("xbox:halo", @"D:\XboxGames\Halo\Content"), X("xbox:forza", @"D:\XboxGames\Forza\Content")];
        var fail = false;
        var svc = new LibraryService(cache, [new FakeScanner(StoreId.Xbox, () => fail ? throw new StoreNotInstalledException(StoreId.Xbox) : scan)])
        {
            DirectoryExists = there.Contains,
        };
        await svc.SyncAsync(new GameAtlasSettings());

        // Just after a restart: the gaming folders aren't found yet. Both games stay.
        fail = true;
        var lib = await svc.SyncAsync(new GameAtlasSettings());
        Assert.Equal(["xbox:forza", "xbox:halo"], lib.Games.Select(g => g.Id).Order());
        Assert.Equal(2, lib.Results.Single().Kept);

        // A scan that skips Halo (its manifest couldn't be read) keeps it while its folder is there.
        fail = false;
        scan = [X("xbox:forza", @"D:\XboxGames\Forza\Content")];
        lib = await svc.SyncAsync(new GameAtlasSettings());
        Assert.Contains(lib.Games, g => g.Id == "xbox:halo");

        // Uninstalled: the folder is gone, so it goes.
        there.Remove(@"D:\XboxGames\Halo\Content");
        lib = await svc.SyncAsync(new GameAtlasSettings());
        Assert.DoesNotContain(lib.Games, g => g.Id == "xbox:halo");
        Assert.Equal(0, lib.Results.Single().Kept);
    }

    [Fact]
    public async Task Epic_and_GOG_games_leave_at_the_first_sync_and_everything_about_them_is_kept() // #467
    {
        using var t = new TempDir();
        var cache = System.IO.Path.Combine(t.Path, "library.json");
        var epic = G("epic:hk", "Hollow Knight", DateTimeOffset.UnixEpoch.AddDays(9)) with { Store = StoreId.Epic, PlaytimeMinutes = 90 };
        await Json.WriteAsync(cache, new GameLibrary { Games = [G("steam:1", "a"), epic, G("gog:1", "w") with { Store = StoreId.Gog }] }, GameAtlasJson.Default.GameLibrary, default);
        var svc = new LibraryService(cache, [new FakeScanner(StoreId.Steam, () => [G("steam:1", "a")])]);
        Assert.False(svc.HadTakenOutGames);

        var lib = await svc.SyncAsync(new GameAtlasSettings { Favourites = ["epic:hk", "steam:1"] });

        Assert.Equal(["steam:1"], lib.Games.Select(g => g.Id));
        Assert.True(svc.HadTakenOutGames);
        var kept = await new LibraryService(svc.TakenOutFile, []).LoadAsync();
        Assert.Equal(["epic:hk", "gog:1"], kept.Games.Select(g => g.Id).Order());
        Assert.Equal(epic, kept.Games.Single(g => g.Id == "epic:hk"));

        await svc.SyncAsync(new GameAtlasSettings()); // later syncs leave the file alone
        Assert.Equal(2, (await new LibraryService(svc.TakenOutFile, []).LoadAsync()).Games.Count);

        // A library that never had any gets no file and no notice.
        var fresh = new LibraryService(System.IO.Path.Combine(t.Path, "other", "library.json"), [new FakeScanner(StoreId.Steam, () => [G("steam:1", "a")])]);
        await fresh.SyncAsync(new GameAtlasSettings());
        Assert.False(fresh.HadTakenOutGames);
    }

    [Fact]
    public async Task MarkPlayedMovesGameToFrontAndSurvivesResync()
    {
        using var t = new TempDir();
        var cache = System.IO.Path.Combine(t.Path, "library.json");
        var svc = new LibraryService(cache, [new FakeScanner(StoreId.Steam, () => [G("steam:1", "a"), G("steam:2", "z")])]);
        await svc.SyncAsync(new GameAtlasSettings());

        await svc.MarkPlayedAsync("steam:2");
        Assert.Equal("z", svc.Current.Games[0].Title);

        var again = await svc.SyncAsync(new GameAtlasSettings()); // store reports no play time
        Assert.Equal("z", again.Games[0].Title);
    }

    [Fact]
    public async Task SettingsRoundTrip()
    {
        using var t = new TempDir();
        var file = System.IO.Path.Combine(t.Path, "settings.json");
        var s = new GameAtlasSettings();
        s.EnabledStores[StoreId.Gog] = false;
        await new SettingsStore(file).SaveAsync(s);
        var loaded = await new SettingsStore(file).LoadAsync();
        Assert.False(loaded.IsEnabled(StoreId.Gog));
        Assert.True(loaded.IsEnabled(StoreId.Steam));
    }

    [Fact]
    public async Task SettingsSaveWaitsOutAReaderAndOverlappingSavesAllLand()
    {
        // A save while another program reads settings.json (a virus scan) used to be refused with "Access
        // to the path is denied", and that ended Game Atlas. It now waits for the reader; saves and loads take turns.
        using var t = new TempDir();
        var file = System.IO.Path.Combine(t.Path, "settings.json");
        var store = new SettingsStore(file);
        await store.SaveAsync(new GameAtlasSettings());
        Task save;
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            save = store.SaveAsync(new GameAtlasSettings { InGameControlsAsked = true });
            await Task.Delay(300);
        }
        await save;
        Assert.True((await new SettingsStore(file).LoadAsync()).InGameControlsAsked);

        var other = new SettingsStore(file);
        await Task.WhenAll(Enumerable.Range(1, 20).Select(i => i % 2 == 0
            ? store.SaveAsync(new GameAtlasSettings { LsStartTaskAsked = i })
            : (Task)other.LoadAsync()));
        Assert.Empty(Directory.GetFiles(t.Path, "*.tmp"));
        var landed = (await new SettingsStore(file).LoadAsync()).LsStartTaskAsked;
        Assert.True(landed is > 0 and <= 20 && landed % 2 == 0, $"one of the saves, whole: {landed}");
    }

    [Fact]
    public async Task SettingsLoadSeesAnotherWriter()
    {
        // Another writer of settings.json: one's save must not bring back the other's old copy.
        using var t = new TempDir();
        var file = System.IO.Path.Combine(t.Path, "settings.json");
        var app = new SettingsStore(file);
        var other = new SettingsStore(file);
        await app.SaveAsync(new GameAtlasSettings());
        var otherCopy = await other.LoadAsync();
        Assert.False(otherCopy.InGameControlsAsked);

        await Task.Delay(30);
        await app.SaveAsync(await app.LoadAsync() with { InGameControlsAsked = true, LsStartTaskAsked = 1 });
        var latest = await other.LoadAsync();
        Assert.True(latest.InGameControlsAsked);
        Assert.Equal(1, latest.LsStartTaskAsked);

        await Task.Delay(30);
        await other.SaveAsync(latest with { LsDelayLowered = true });
        var back = await app.LoadAsync();
        Assert.True(back.LsDelayLowered);
        Assert.True(back.InGameControlsAsked);
    }
}
