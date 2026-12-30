using System.ComponentModel;
using System.Net;
using System.Text;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.Tests;

/// <summary>Answers requests from a table and records them.</summary>
internal sealed class FakeHttp : HttpMessageHandler
{
    public List<HttpRequestMessage> Requests { get; } = [];
    /// <summary>When each request arrived, to check pacing.</summary>
    public List<DateTimeOffset> Times { get; } = [];
    public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.NotFound);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Requests.Add(request);
        Times.Add(DateTimeOffset.UtcNow);
        return Task.FromResult(Respond(request));
    }

    public static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Bytes(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };
}

public class LaunchErrorsTests
{
    private static Game G(LaunchTarget launch, StoreId store = StoreId.Xbox) => new()
    {
        Id = "x:1", Store = store, StoreGameId = "1", Title = "Hades", Launch = launch,
    };

    [Fact]
    public void ExplainsMissingExesAndUnregisteredLinks()
    {
        Assert.Contains("Couldn't find Hades's program (Hades.exe)",
            LaunchErrors.Describe(G(new ExeLaunch(@"C:\Games\Hades\Hades.exe", [], null)), new Win32Exception(2)));
        Assert.Contains("its store app doesn't seem to be installed",
            LaunchErrors.Describe(G(new UriLaunch("steam://x"), StoreId.Steam), new Win32Exception(1155)));
        Assert.Equal("Couldn't start Hades: boom", LaunchErrors.Describe(G(new UriLaunch("x:")), new InvalidOperationException("boom")));
    }

    [Fact]
    public void StatusNamesTheLauncher()
    {
        Assert.Equal("Starting via", LaunchErrors.Status(G(new UriLaunch("steam://"), StoreId.Steam)));
        Assert.Equal(StoreId.Steam, LaunchErrors.Via(G(new UriLaunch("steam://"), StoreId.Steam)));
        Assert.Equal("Starting…", LaunchErrors.Status(G(new ExeLaunch(@"C:\Games\Hades.exe", [], null))));
    }
}

public class SettingsTests
{
    [Fact]
    public async Task NewSettingsRoundTripAndOldFilesGetDefaults()
    {
        using var t = new TempDir();
        var path = Path.Combine(t.Path, "settings.json");
        var settings = new GameAtlasSettings
        {
            Backdrop = BackdropMode.Dimmed,
            LaunchSplash = false,
            Sounds = new SoundSettings { Enabled = false, Volume = 0.3 },
        };
        await new SettingsStore(path).SaveAsync(settings);
        var loaded = await new SettingsStore(path).LoadAsync();
        Assert.Equal(BackdropMode.Dimmed, loaded.Backdrop);
        Assert.False(loaded.LaunchSplash);
        Assert.Equal(0.3, loaded.Sounds.Volume);

        File.WriteAllText(path, """{ "enabledStores": { "Steam": false } }""");
        var old = await new SettingsStore(path).LoadAsync();
        Assert.False(old.IsEnabled(StoreId.Steam));
        Assert.True(old.IsEnabled(StoreId.Gog));
        Assert.True(old.Sounds.Enabled);
        Assert.True(old.LaunchSplash);
        Assert.Equal(BackdropMode.On, old.Backdrop);
    }

    /// <summary>#122: settings written by 0.7 and 0.8 carry the old Lossless Scaling block; it's ignored, not an error.</summary>
    [Fact]
    public async Task OldLosslessBlockIsIgnored()
    {
        using var t = new TempDir();
        var path = Path.Combine(t.Path, "settings.json");
        File.WriteAllText(path, """
            { "launchSplash": false,
              "lossless": { "exePathOverride": "D:\\LS\\LosslessScaling.exe", "closeOnReturn": true, "autoScaleDelay": 5,
                            "toggleButtons": "View+RB", "defaults": { "enabled": false, "scalingType": "LS1" },
                            "games": { "steam:1": { "enabled": true, "sharpness": 7 } } },
              "favourites": ["steam:1"] }
            """);
        var loaded = await new SettingsStore(path).LoadAsync();
        Assert.False(loaded.LaunchSplash);
        Assert.Contains("steam:1", loaded.Favourites);
    }
}
