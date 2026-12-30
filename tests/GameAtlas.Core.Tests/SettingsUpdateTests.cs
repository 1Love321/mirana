using GameAtlas.Core.FrameGen;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;
using Xunit;

namespace GameAtlas.Core.Tests;

/// <summary>#214: the player's choice, kept beside settings.json.</summary>
public class SettingsUpdateTests
{
    [Fact]
    public void The_choice_is_kept_beside_the_marker()
    {
        using var dir = new TempDir();
        Assert.Null(OnceMarker.Choice(dir.Path, OnceMarker.InGameControls));
        OnceMarker.SetChoice(dir.Path, OnceMarker.InGameControls, true);
        Assert.True(OnceMarker.Choice(dir.Path, OnceMarker.InGameControls));
        OnceMarker.SetChoice(dir.Path, OnceMarker.InGameControls, false);
        Assert.False(OnceMarker.Choice(dir.Path, OnceMarker.InGameControls));
    }
}
