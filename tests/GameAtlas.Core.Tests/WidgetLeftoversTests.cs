using GameAtlas.Core.Services;

namespace GameAtlas.Core.Tests;

/// <summary>#378: what the Game Bar widget left on an install that had it.</summary>
public class WidgetLeftoversTests
{
    [Fact]
    public void Only_the_widgets_files_go()
    {
        using var dir = new TempDir();
        foreach (var f in WidgetLeftovers.Files) dir.Write(f, "x");
        string[] kept = ["settings.json", "library.json", "log.txt", "ls-backups/Settings.xml"];
        Directory.CreateDirectory(Path.Combine(dir.Path, "ls-backups"));
        foreach (var f in kept) File.WriteAllText(Path.Combine(dir.Path, f), "x");

        Assert.True(WidgetLeftovers.WereHere(dir.Path, offered: false));
        Assert.Equal(WidgetLeftovers.Files, WidgetLeftovers.Delete(dir.Path));
        Assert.All(kept, f => Assert.True(File.Exists(Path.Combine(dir.Path, f)), f));
        Assert.False(WidgetLeftovers.WereHere(dir.Path, offered: false));
        Assert.Empty(WidgetLeftovers.Delete(dir.Path));
    }

    [Fact]
    public void A_new_install_never_had_it()
    {
        using var dir = new TempDir();
        Assert.False(WidgetLeftovers.WereHere(dir.Path, offered: false));
        Assert.True(WidgetLeftovers.WereHere(dir.Path, offered: true)); // the card was shown, the widget never opened
    }

    [Fact]
    public async Task Settings_from_a_build_with_the_widget_still_load_and_lose_its_fields()
    {
        using var dir = new TempDir();
        var file = dir.Write("settings.json", "{ \"inGameControlsEnabled\": true, \"widgetTipShown\": true, \"widgetTab\": \"image\", \"frameGenByGame\": { \"steam:1\": { \"multiplier\": 3 } } }");
        var store = new SettingsStore(file);
        var settings = await store.LoadAsync();
        Assert.True(settings.InGameControlsEnabled);
        Assert.Equal(3, settings.FrameGenByGame!.Value.GetProperty("steam:1").GetProperty("multiplier").GetInt32());
        await store.SaveAsync(settings);
        Assert.DoesNotContain("widget", File.ReadAllText(file), StringComparison.OrdinalIgnoreCase);
    }
}
