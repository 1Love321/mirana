using System.Text.Json;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;
using GameAtlas.Core.Terms;

namespace GameAtlas.Core.Tests;

/// <summary>#465: Lossless Scaling is out for now. The player's values stay in settings.json, and its start task can be removed.</summary>
public class LosslessGoneTests
{
    [Fact]
    public async Task The_players_values_survive_loading_and_saving()
    {
        const string games = "{\"steam:1\":{\"state\":\"On\",\"multiplier\":3,\"scaling\":{\"type\":\"FSR\"}}}";
        using var dir = new TempDir();
        var file = dir.Write("settings.json", $"{{ \"FrameGenByGame\": {games}, \"LsProfileTitles\": {{ \"steam:1\": \"GameAtlas\" }}, \"LsDelayLowered\": true }}");
        var store = new SettingsStore(file);
        await store.SaveAsync(await store.LoadAsync() with { BackdropMotion = false });
        var back = await new SettingsStore(file).LoadAsync();
        Assert.False(back.BackdropMotion);
        Assert.True(back.LsDelayLowered);
        Assert.True(JsonElement.DeepEquals(JsonDocument.Parse(games).RootElement, back.FrameGenByGame!.Value));
        Assert.Equal("GameAtlas", back.LsProfileTitles!.Value.GetProperty("steam:1").GetString());
    }

    [Fact]
    public async Task A_new_install_has_none_of_them()
    {
        using var dir = new TempDir();
        var store = new SettingsStore(Path.Combine(dir.Path, "settings.json"));
        await store.SaveAsync(await store.LoadAsync());
        Assert.Null((await new SettingsStore(Path.Combine(dir.Path, "settings.json")).LoadAsync()).FrameGenByGame);
    }

    [Theory]
    [InlineData(0, "\"\\GameAtlas\\LosslessScaling\",\"N/A\",\"Ready\"", "", LsStartTask.State.Found)]
    [InlineData(1, "", "ERROR: The system cannot find the file specified.", LsStartTask.State.Gone)]
    [InlineData(1, "", "ERROR: Access is denied.", LsStartTask.State.Unknown)]
    [InlineData(0, "", "", LsStartTask.State.Unknown)]
    public void Only_a_clear_answer_counts(int exit, string output, string error, LsStartTask.State expected) =>
        Assert.Equal(expected, LsStartTask.Read(exit, output, error));

    [Fact]
    public void It_asks_three_times_and_only_while_the_task_is_there()
    {
        Assert.Equal([true, true, true, false], Enumerable.Range(0, 4).Select(n => LsStartTask.ShouldAsk(LsStartTask.State.Found, n)));
        Assert.False(LsStartTask.ShouldAsk(LsStartTask.State.Gone, 0));
        Assert.False(LsStartTask.ShouldAsk(LsStartTask.State.Unknown, 0));
    }

    [Fact]
    public void The_terms_no_longer_mention_it_and_do_not_ask_again()
    {
        var text = string.Join("\n", BetaTerms.Cards.Select(c => c.Title + c.Text).Concat(BetaTerms.Sections.Select(s => s.Heading + s.Body)).Concat(AboutTexts.WhatsNew));
        Assert.DoesNotContain("Lossless", text);
        Assert.DoesNotContain("frame generation", text, StringComparison.OrdinalIgnoreCase);
        Assert.False(BetaTerms.NeedsConsent(new GameAtlasSettings { TermsAcceptedVersion = "beta-1.0" }));
        Assert.False(BetaTerms.NeedsConsent(new GameAtlasSettings { TermsAcceptedVersion = "beta-1.1" }));
    }

    [Fact]
    public void The_choice_is_kept_beside_the_marker()
    {
        using var dir = new TempDir();
        Assert.Null(OnceMarker.Choice(dir.Path, OnceMarker.SquareTiles));
        OnceMarker.SetChoice(dir.Path, OnceMarker.SquareTiles, true);
        Assert.True(OnceMarker.Choice(dir.Path, OnceMarker.SquareTiles));
        OnceMarker.SetChoice(dir.Path, OnceMarker.SquareTiles, false);
        Assert.False(OnceMarker.Choice(dir.Path, OnceMarker.SquareTiles));
    }
}
