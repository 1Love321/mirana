using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Details;

/// <summary>#468: what a game's own store says about it. Every part can be missing.</summary>
public sealed record StoreAnswer(string? Text = null, string? Full = null, string? Year = null, string? Developer = null,
    string? Category = null, IReadOnlyList<int>? Tags = null, string? Cover = null, string? Hero = null);

/// <summary>#468: the language and region asked for: the player's Windows ones, then English.</summary>
public sealed record StoreLocale(string Language, string Region)
{
    public static StoreLocale English { get; } = new("en-US", "US");
    public bool IsEnglish => Language.StartsWith("en", StringComparison.OrdinalIgnoreCase);

    public static StoreLocale From(CultureInfo culture, string? region)
    {
        var language = culture.Name.Length > 0 ? culture.Name : English.Language;
        return new(language, region is { Length: 2 } r && r.All(char.IsAsciiLetter) ? r.ToUpperInvariant() : English.Region);
    }

    /// <summary>What Steam's store calls the language; English for one it doesn't have.</summary>
    public string SteamLanguage => Language.ToLowerInvariant() switch
    {
        "zh-tw" or "zh-hk" or "zh-mo" or "zh-hant" or "zh-hant-tw" or "zh-hant-hk" => "tchinese",
        "pt-br" => "brazilian",
        "es-es" or "es" => "spanish",
        var l => l.Split('-')[0] switch
        {
            "zh" => "schinese", "es" => "latam", "pt" => "portuguese", "de" => "german", "fr" => "french", "it" => "italian", "ja" => "japanese",
            "ko" => "koreana", "ru" => "russian", "pl" => "polish", "nl" => "dutch", "sv" => "swedish", "da" => "danish", "fi" => "finnish",
            "nb" or "nn" or "no" => "norwegian", "tr" => "turkish", "th" => "thai", "uk" => "ukrainian", "cs" => "czech", "hu" => "hungarian",
            "ro" => "romanian", "bg" => "bulgarian", "el" => "greek", "vi" => "vietnamese", "ar" => "arabic", "id" => "indonesian",
            _ => "english",
        },
    };
}

/// <summary>#468: a Steam game's details from its public store page's data. Asked by the game's public app ID only.</summary>
public static partial class SteamStore
{
    /// <summary>The app ID of a game Steam itself sells; null for a shortcut (its number isn't an app ID) or any other store.</summary>
    public static string? AppId(Game game) =>
        game.Store == StoreId.Steam && game.Shortcut is null && game.Other is null
        && game.StoreGameId is { Length: > 0 and < 12 } id && id.All(char.IsAsciiDigit) ? id : null;

    public static string Url(string appId, StoreLocale locale) =>
        $"https://store.steampowered.com/api/appdetails?appids={appId}&filters=basic,developers,release_date&l={locale.SteamLanguage}";

    /// <summary>#466: Steam's own poster for a game it sells.</summary>
    public static string Poster(int appId) => $"https://shared.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900.jpg";

    /// <summary>Null when Steam answered without this app (it left the store).</summary>
    public static StoreAnswer? Parse(string json, string appId)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty(appId, out var app)
            || !app.TryGetProperty("success", out var ok) || ok.ValueKind != JsonValueKind.True
            || !app.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) return null;
        var full = StoreJson.Text(data, "short_description") is { } raw ? StoreText.Plain(raw) : null;
        var developer = data.TryGetProperty("developers", out var d) && d.ValueKind == JsonValueKind.Array
            ? d.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) : null;
        var year = data.TryGetProperty("release_date", out var r) && r.ValueKind == JsonValueKind.Object
            && !(r.TryGetProperty("coming_soon", out var soon) && soon.ValueKind == JsonValueKind.True) ? StoreText.Year(StoreJson.Text(r, "date")) : null;
        return new StoreAnswer(SynopsisText.Trim(full), full, year, developer?.Trim());
    }
}

/// <summary>
/// #468: an Xbox game's details, poster and background from the Microsoft Store's catalogue. Asked by the game's package
/// family name, a language and a region; nothing about the player. The catalogue has no public documentation, so every
/// part of the answer is optional here and what was saved before stays when it stops answering.
/// </summary>
public static class MicrosoftCatalogue
{
    /// <summary>Without fieldsTemplate=Details the catalogue answers with a summary: no description, category or package name.</summary>
    public static string Url(string familyName, StoreLocale locale) =>
        "https://displaycatalog.mp.microsoft.com/v7.0/products/lookup?fieldsTemplate=Details&alternateId=PackageFamilyName&value=" + Uri.EscapeDataString(familyName)
        + $"&market={locale.Region}&languages={(locale.IsEnglish ? locale.Language : locale.Language + ",en-US")},neutral";

    /// <summary>The game among the products that came back (add-ons and bundles come with it): the one whose family name is the game's. Null when none is.</summary>
    public static StoreAnswer? Parse(string json, string familyName)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("Products", out var products) || products.ValueKind != JsonValueKind.Array) return null;
        var mine = products.EnumerateArray().Where(p => p.ValueKind == JsonValueKind.Object && IsOf(p, familyName))
            .OrderByDescending(p => string.Equals(StoreJson.Text(p, "ProductKind"), "Game", StringComparison.OrdinalIgnoreCase)).ToList();
        if (mine.Count == 0) return null;
        var game = mine[0];

        var local = First(game, "LocalizedProperties");
        var raw = local is { } l ? StoreJson.Text(l, "ShortDescription") ?? StoreJson.Text(l, "ProductDescription") : null;
        var whole = local is { } l2 ? StoreJson.Text(l2, "ProductDescription") ?? raw : null;
        var developer = local is { } l3 ? StoreJson.Text(l3, "DeveloperName") ?? StoreJson.Text(l3, "PublisherName") : null;
        var year = First(game, "MarketProperties") is { } m ? StoreText.Year(StoreJson.Text(m, "OriginalReleaseDate")) : null;

        var categories = new List<string>();
        if (game.TryGetProperty("Properties", out var props) && props.ValueKind == JsonValueKind.Object)
        {
            if (props.TryGetProperty("Categories", out var many) && many.ValueKind == JsonValueKind.Array)
                categories.AddRange(many.EnumerateArray().Where(c => c.ValueKind == JsonValueKind.String).Select(c => c.GetString()!));
            if (StoreJson.Text(props, "Category") is { } one && !categories.Contains(one, StringComparer.OrdinalIgnoreCase)) categories.Add(one);
        }
        categories.RemoveAll(c => string.IsNullOrWhiteSpace(c) || c.Equals("Games", StringComparison.OrdinalIgnoreCase) || c.Equals("Other", StringComparison.OrdinalIgnoreCase));

        // The store writes long texts with line breaks and headings; Home takes the first whole sentences.
        var text = raw is null ? null : HomeFacts.Description(StoreText.Plain(raw));
        return new StoreAnswer(SynopsisText.Trim(text) ?? SynopsisText.Trim(HomeFacts.Description(whole is null ? null : StoreText.Plain(whole))),
            whole is null ? null : StoreText.Plain(whole), year is "1753" or "2799" ? null : year, developer,
            categories.FirstOrDefault(), GameGenres.FromXbox(categories),
            Cover: local is { } a ? Image(a, "Poster", 720, 1080) : null, Hero: local is { } b ? Image(b, "SuperHeroArt", 1920, 1080) : null);
    }

    private static bool IsOf(JsonElement product, string familyName)
    {
        bool Same(JsonElement holder) => string.Equals(StoreJson.Text(holder, "PackageFamilyName"), familyName, StringComparison.OrdinalIgnoreCase);
        if (product.TryGetProperty("Properties", out var p) && p.ValueKind == JsonValueKind.Object && Same(p)) return true;
        foreach (var sku in Items(product, "DisplaySkuAvailabilities"))
            if (sku.TryGetProperty("Sku", out var s) && s.ValueKind == JsonValueKind.Object && s.TryGetProperty("Properties", out var sp) && sp.ValueKind == JsonValueKind.Object
                && Items(sp, "Packages").Any(Same)) return true;
        return false;
    }

    /// <summary>The originals are up to 16 MB each; the store's image server scales them down to the size asked for.</summary>
    private static string? Image(JsonElement local, string purpose, int width, int height)
    {
        var best = Items(local, "Images").Where(i => string.Equals(StoreJson.Text(i, "ImagePurpose"), purpose, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(i => i.TryGetProperty("Width", out var w) && w.TryGetInt32(out var n) ? n : 0).Select(i => StoreJson.Text(i, "Uri")).FirstOrDefault(u => u is not null);
        if (best is null) return null;
        var url = best.StartsWith("//", StringComparison.Ordinal) ? "https:" + best : best;
        return Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
            ? u.Host == "store-images.s-microsoft.com" && u.Query.Length == 0 ? $"{url}?w={width}&h={height}&q=90" : url : null;
    }

    private static IEnumerable<JsonElement> Items(JsonElement holder, string name) =>
        holder.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object) : [];

    private static JsonElement? First(JsonElement holder, string name)
    {
        foreach (var x in Items(holder, name)) return x;
        return null;
    }
}

internal static class StoreJson
{
    public static string? Text(JsonElement holder, string name) =>
        holder.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { } s && !string.IsNullOrWhiteSpace(s) ? s : null;
}

internal static partial class StoreText
{
    /// <summary>Tags out, entities decoded, paragraphs kept.</summary>
    public static string Plain(string raw) => SynopsisText.Plain(WebUtility.HtmlDecode(Tags().Replace(raw, " ")));

    /// <summary>The year in a date as a store writes it, in any language ("26 Feb, 2016", "2016年2月26日").</summary>
    public static string? Year(string? date) => date is not null && YearPattern().Match(date) is { Success: true } m ? m.Value : null;

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();
    [GeneratedRegex(@"(?<!\d)(?:17|19|20|27)\d\d(?!\d)")]
    private static partial Regex YearPattern();
}
