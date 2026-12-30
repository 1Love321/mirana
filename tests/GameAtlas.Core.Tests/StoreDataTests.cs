using System.Globalization;
using System.Net;
using GameAtlas.Core.Details;
using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.Tests;

/// <summary>#468: descriptions, developer, year, genres and Xbox artwork from each game's own store.</summary>
public class StoreDataTests : IDisposable
{
    private readonly TempDir _t = new();
    public void Dispose() => _t.Dispose();

    private const string Pfn = "Moonlit.Halls_8wekyb3d8bbwe";

    private static Game Steam(string appId, string title = "Hollow Deep", int? daysAgo = null, bool installed = true) => new()
    {
        Id = "steam:" + appId, Store = StoreId.Steam, StoreGameId = appId, Title = title, Launch = new UriLaunch("x:"),
        Install = installed ? InstallState.Installed : InstallState.NotInstalled,
        LastPlayed = daysAgo is { } d ? DateTimeOffset.UtcNow.AddDays(-d) : null,
    };

    private static Game Xbox(string pfn = Pfn) => new() { Id = "xbox:" + pfn, Store = StoreId.Xbox, StoreGameId = pfn, Title = "Moonlit Halls", Launch = new UriLaunch("x:") };

    private static string SteamJson(string id, string text = "Dig deep. Find the light &amp; the way out.") =>
        """{"ID":{"success":true,"data":{"short_description":"TEXT<br>","developers":["Moonlit","Other"],"release_date":{"coming_soon":false,"date":"2016年2月26日"}}}}"""
            .Replace("ID", id).Replace("TEXT", text);

    private static string XboxJson(string pfn = Pfn, string text = "Walk the halls. Mind the moon.") => $$$"""
        {"Products":[
          {"ProductKind":"Durable","LocalizedProperties":[{"ShortDescription":"An add-on."}],"Properties":{"PackageFamilyName":"Someone.Else_8wekyb3d8bbwe"}},
          {"ProductKind":"Game",
           "LocalizedProperties":[{"DeveloperName":"Moonlit Games","PublisherName":"Big","ShortDescription":"{{{text}}}","ProductDescription":"{{{text}}}\r\n\r\nFEATURES\r\nMany halls.",
             "Images":[{"ImagePurpose":"Logo","Uri":"//store-images.s-microsoft.com/image/logo","Width":300},
                       {"ImagePurpose":"Poster","Uri":"//store-images.s-microsoft.com/image/small","Width":720},
                       {"ImagePurpose":"Poster","Uri":"//store-images.s-microsoft.com/image/poster","Width":1440},
                       {"ImagePurpose":"SuperHeroArt","Uri":"//store-images.s-microsoft.com/image/hero","Width":1920}]}],
           "MarketProperties":[{"OriginalReleaseDate":"2021-05-04T00:00:00.0000000Z"}],
           "Properties":{"PackageFamilyName":"{{{pfn}}}","Category":"Role playing","Categories":["Games","Role playing","Action & adventure"]}}]}
        """;

    private SynopsisService Service(FakeHttp http, StoreLocale? locale = null) => new(new HttpClient(http), Path.Combine(_t.Path, "s.json"), "x", locale);

    [Fact]
    public async Task A_Steam_game_asks_Steam_by_its_app_id_and_nobody_else()
    {
        var http = new FakeHttp { Respond = _ => FakeHttp.Json(SteamJson("7")) };
        var service = Service(http, new StoreLocale("de-DE", "DE"));
        var game = Steam("7") with { Tags = [492, GameGenres.Platformer, GameGenres.Action] };

        Assert.True(await service.LookupAsync(game));

        Assert.Equal(new Synopsis("Dig deep. Find the light & the way out.", "From", StoreId.Steam), service.For(game));
        var d = service.Details(game);
        Assert.Equal("Platformer · 2016 · Moonlit", d.Facts);
        Assert.Equal(StoreId.Steam, d.CreditStore);
        Assert.Equal([GameGenres.Platformer, GameGenres.Action], service.Genres(game));
        var url = Assert.Single(http.Requests).RequestUri!;
        Assert.Equal("store.steampowered.com", url.Host);
        Assert.Contains("appids=7&", url.Query);
        Assert.Contains("l=german", url.Query);
    }

    [Fact]
    public async Task An_Xbox_game_gets_its_text_facts_genres_and_artwork_from_the_Microsoft_Store()
    {
        var http = new FakeHttp { Respond = _ => FakeHttp.Json(XboxJson()) };
        var service = Service(http);

        Assert.True(await service.LookupAsync(Xbox()));

        Assert.Equal(new Synopsis("Walk the halls. Mind the moon.", "From", StoreId.Xbox), service.For(Xbox()));
        Assert.Equal("RPG · 2021 · Moonlit Games", service.Details(Xbox()).Facts);
        Assert.Contains("Many halls.", service.Details(Xbox()).Text);
        Assert.Equal([GameGenres.Rpg, GameGenres.Action, GameGenres.Adventure], service.Genres(Xbox()));
        Assert.Equal(new GameArt("https://store-images.s-microsoft.com/image/poster?w=720&h=1080&q=90", "https://store-images.s-microsoft.com/image/hero?w=1920&h=1080&q=90"), service.Art(Xbox()));
        var url = Assert.Single(http.Requests).RequestUri!;
        Assert.Equal("displaycatalog.mp.microsoft.com", url.Host);
        Assert.Contains("value=" + Pfn, url.Query);
        Assert.Contains("market=US&languages=en-US", url.Query);
    }

    [Fact]
    public void Another_games_answer_is_never_used()
    {
        Assert.Null(MicrosoftCatalogue.Parse(XboxJson("Another.Game_8wekyb3d8bbwe"), Pfn));
        Assert.Null(MicrosoftCatalogue.Parse("""{"Products":[]}""", Pfn));
        Assert.Null(MicrosoftCatalogue.Parse("""{"message":"changed"}""", Pfn));
        // The family name can also sit on the package itself.
        var inPackage = """{"Products":[{"ProductKind":"Game","LocalizedProperties":[{"ShortDescription":"Hi there."}],"DisplaySkuAvailabilities":[{"Sku":{"Properties":{"Packages":[{"PackageFamilyName":"moonlit.halls_8wekyb3d8bbwe"}]}}}]}]}""";
        Assert.Equal("Hi there.", MicrosoftCatalogue.Parse(inPackage, Pfn)!.Text);
    }

    [Fact]
    public async Task English_fills_in_when_the_players_language_has_no_text()
    {
        var http = new FakeHttp { Respond = r => FakeHttp.Json(r.RequestUri!.Query.Contains("fi-FI") ? """{"Products":[]}""" : XboxJson()) };
        var service = Service(http, new StoreLocale("fi-FI", "FI"));
        await service.LookupAsync(Xbox());
        Assert.Equal("Walk the halls. Mind the moon.", service.For(Xbox())!.Text);
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public async Task When_the_catalogue_stops_answering_what_was_saved_stays()
    {
        var http = new FakeHttp { Respond = _ => FakeHttp.Json(XboxJson()) };
        await Service(http).LookupAsync(Xbox());
        var file = Path.Combine(_t.Path, "s.json");
        File.WriteAllText(file, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(file), "\"CheckedAt\":\"[^\"]*\"", "\"CheckedAt\":\"2020-01-01T00:00:00Z\""));

        http.Respond = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);
        var later = Service(http);
        Assert.True(later.Needs(Xbox(), DateTimeOffset.UtcNow));
        await later.LookupAsync(Xbox());
        Assert.NotNull(later.For(Xbox()));

        http.Respond = _ => FakeHttp.Json("""{"Products":[]}"""); // the game left the store
        await later.LookupAsync(Xbox());
        Assert.False(later.Needs(Xbox(), DateTimeOffset.UtcNow));
        Assert.Equal(StoreId.Xbox, later.For(Xbox())!.CreditStore);
        Assert.NotNull(later.Art(Xbox()));
    }

    [Fact]
    public async Task An_older_IGDB_or_Wikipedia_text_is_replaced_by_the_stores_and_the_players_own_stays()
    {
        _t.Write("s.json", "{\"steam:7\":{\"Text\":\"Old words.\",\"Own\":\"Mine.\",\"Source\":\"IGDB\",\"Rules\":5,\"CheckedAt\":\"" + DateTimeOffset.UtcNow.ToString("o") + "\",\"ForTitle\":\"Hollow Deep\"}}");
        var service = Service(new FakeHttp { Respond = _ => FakeHttp.Json(SteamJson("7")) });
        Assert.True(service.Needs(Steam("7"), DateTimeOffset.UtcNow));
        await service.LookupAsync(Steam("7"));
        Assert.Equal(new Synopsis("Mine.", null), service.For(Steam("7")));
        service.SetOwn(Steam("7"), null);
        Assert.StartsWith("Dig deep.", service.For(Steam("7"))!.Text);
    }

    [Fact]
    public async Task The_fill_takes_installed_games_first_waits_while_a_game_runs_and_tells_what_it_found()
    {
        var http = new FakeHttp();
        http.Respond = r => FakeHttp.Json(SteamJson(System.Web.HttpUtility.ParseQueryString(r.RequestUri!.Query)["appids"]!));
        var service = Service(http);
        var shortcut = Steam("9") with { Id = "steam:sc", Shortcut = new SteamShortcut { AppId = 3123456789, Name = "x", Program = "C:\\x.exe" } };
        var found = new List<string>();
        await service.FillAsync([Steam("1", installed: false, daysAgo: 0), Steam("2", daysAgo: 9), Steam("3", daysAgo: 1), shortcut], () => false, g => found.Add(g.StoreGameId), pace: TimeSpan.Zero);
        Assert.Equal(["3", "2", "1"], found);

        using var cts = new CancellationTokenSource(200);
        var before = http.Requests.Count;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.FillAsync([Steam("4")], () => true, _ => { }, cts.Token, TimeSpan.Zero));
        Assert.Equal(before, http.Requests.Count);
    }

    [Fact]
    public async Task A_store_that_refuses_waits_while_the_other_goes_on_and_offline_stops()
    {
        var http = new FakeHttp { Respond = r => r.RequestUri!.Host.Contains("steam") ? new HttpResponseMessage(HttpStatusCode.TooManyRequests) : FakeHttp.Json(XboxJson()) };
        var service = Service(http);
        using var cts = new CancellationTokenSource(400);
        var found = new List<Game>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.FillAsync([Steam("1", daysAgo: 1), Steam("2", daysAgo: 2), Xbox()], () => false, found.Add, cts.Token, TimeSpan.Zero));
        Assert.Equal([StoreId.Xbox], found.Select(g => g.Store));
        Assert.Single(http.Requests, r => r.RequestUri!.Host.Contains("steam"));

        var offline = new FakeHttp { Respond = _ => throw new HttpRequestException("offline") };
        await Service(offline).FillAsync([.. Enumerable.Range(10, 9).Select(i => Steam(i.ToString()))], () => false, _ => { }, pace: TimeSpan.Zero);
        Assert.Equal(3, offline.Requests.Count);
    }

    [Fact]
    public void Only_a_game_Steam_sells_has_an_app_id()
    {
        Assert.Equal("7", SteamStore.AppId(Steam("7")));
        Assert.Null(SteamStore.AppId(Steam("not-a-number")));
        Assert.Null(SteamStore.AppId(Xbox()));
        Assert.True(SynopsisService.FromStore(Xbox()));
        Assert.Null(SteamStore.Parse("""{"1":{"success":false}}""", "1"));
    }

    [Theory]
    [InlineData("de-DE", "DE", "german", "DE")]
    [InlineData("pt-BR", "br", "brazilian", "BR")]
    [InlineData("zh-TW", null, "tchinese", "US")]
    [InlineData("es-MX", "419", "latam", "US")]
    [InlineData("cy-GB", "GB", "english", "GB")]
    public void The_language_and_region_are_Windows_own(string culture, string? region, string steam, string expected)
    {
        var l = StoreLocale.From(CultureInfo.GetCultureInfo(culture), region);
        Assert.Equal((steam, expected, culture), (l.SteamLanguage, l.Region, l.Language));
    }

    [Fact]
    public void Sentences_end_in_Japanese_too()
    {
        var one = string.Concat(Enumerable.Repeat("月", 100)) + "。";
        Assert.Equal(one, SynopsisText.Trim(one + one));
    }

    [Fact]
    public void Steams_files_give_tags_and_where_the_artwork_is()
    {
        var common = new Dictionary<string, object>
        {
            ["store_tags"] = new Dictionary<string, object> { ["0"] = 1774, ["1"] = 19 },
            ["genres"] = new Dictionary<string, object> { ["0"] = 1 },
        };
        Assert.Equal([1774, 19], SteamAppInfo.Tags(common)!);
        common.Remove("store_tags");
        Assert.Equal([19], SteamAppInfo.Tags(common)!);
        Assert.Null(SteamAppInfo.Tags([]));

        var hashed = new GameArt(Cover: "abc/library_600x900.jpg");
        var file = _t.Write("Steam/appcache/librarycache/7/abc/library_600x900.jpg", "jpg");
        var art = SteamScanner.FindArt(Path.Combine(_t.Path, "Steam"), "7", hashed);
        Assert.Equal(Path.GetFullPath(file), Path.GetFullPath(art.Cover!));
        Assert.EndsWith("/8/abc/library_600x900.jpg", SteamScanner.FindArt(Path.Combine(_t.Path, "Steam"), "8", hashed).Cover);
        Assert.EndsWith("/8/library_hero.jpg", SteamScanner.FindArt(Path.Combine(_t.Path, "Steam"), "8", hashed).Hero);
    }

    [Fact]
    public void The_xbox_request_asks_for_the_details_not_the_summary() =>
        Assert.Contains("fieldsTemplate=Details", MicrosoftCatalogue.Url(Pfn, StoreLocale.English));

    [Fact]
    public void The_store_s_summary_answer_has_nothing_to_show() =>
        Assert.Null(MicrosoftCatalogue.Parse("""{"BigIds":["9NNX1VVR3KNQ"],"HasMorePages":false,"Products":[{"ProductId":"9NNX1VVR3KNQ","ProductKind":"Game","LocalizedProperties":[{"ProductTitle":"Forza Horizon 5"}]}],"TotalResultCount":7}""", Pfn));
}
