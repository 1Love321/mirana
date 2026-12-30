using GameAtlas.Core.Models;

namespace GameAtlas.Core.Tests;

/// <summary>#456: the six accent colours.</summary>
public class AccentColoursTests
{
    private const int Background = 0x101218;

    [Fact]
    public void Text_on_every_accent_can_be_read() =>
        Assert.All(AccentColours.All, a => Assert.True(AccentColours.Contrast(a.Fill, a.Ink) >= 3, $"{a.Name}: {AccentColours.Contrast(a.Fill, a.Ink):0.0}"));

    [Fact]
    public void The_line_reads_on_the_dark_background_better_than_the_fill() => Assert.All(AccentColours.All, a =>
    {
        Assert.True(AccentColours.Contrast(a.Line, Background) >= 4.5, a.Name);
        Assert.True(AccentColours.Contrast(a.Line, Background) > AccentColours.Contrast(a.Fill, Background), a.Name);
    });

    [Fact]
    public void Violet_is_the_default_and_stands_in_for_an_unknown_one()
    {
        Assert.Equal(AccentColour.Violet, new GameAtlasSettings().Accent);
        Assert.Equal("Violet", AccentColours.Get((AccentColour)99).Name);
        Assert.Equal(Enum.GetValues<AccentColour>(), AccentColours.All.Select(a => a.Id));
    }
}
