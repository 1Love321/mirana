using GameAtlas.Core.Navigation;

namespace GameAtlas.Core.Tests;

/// <summary>#463: one scale for the layout and the text.</summary>
public class DesignBoardTests
{
    [Theory]
    [InlineData(1920, 1080, 1.0, 0.9)]
    [InlineData(1920, 1080, 1.25, 0.9)]
    [InlineData(1920, 1080, 1.5, 0.9)]
    [InlineData(1920, 1200, 1.5, 1.0)]
    [InlineData(1280, 800, 1.0, 2 / 3.0)]
    [InlineData(1280, 720, 1.0, 0.6)]
    [InlineData(3840, 2160, 3.0, 1.8)]
    public void A_design_px_is_the_same_screen_px_at_any_display_scaling(double screenWidth, double screenHeight, double scaling, double expected)
    {
        var board = DesignBoard.For(screenWidth / scaling, screenHeight / scaling);
        Assert.Equal(expected, DesignBoard.Unit * board.Zoom * scaling, 6);
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 800)]
    [InlineData(2560, 1080)]
    [InlineData(1000, 1000)]
    public void The_board_fills_the_window_and_is_never_smaller_than_the_design(double width, double height)
    {
        var board = DesignBoard.For(width, height);
        Assert.Equal(width, board.Width * board.Zoom, 6);
        Assert.Equal(height, board.Height * board.Zoom, 6);
        Assert.True(board.Width >= DesignBoard.UnitWidth - 1e-6 && board.Height >= DesignBoard.UnitHeight - 1e-6);
    }

    [Fact]
    public void The_smallest_text_is_25_px_on_a_1080p_screen()
    {
        var board = DesignBoard.For(1920, 1080);
        Assert.True(DesignBoard.SmallestText * DesignBoard.Unit * board.Zoom >= 25);
    }

    [Fact]
    public void A_window_with_no_size_keeps_the_design() => Assert.Equal(DesignBoard.Default, DesignBoard.For(0, 0));
}
