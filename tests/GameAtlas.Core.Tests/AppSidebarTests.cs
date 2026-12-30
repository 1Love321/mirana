using GameAtlas.Core.Navigation;

namespace GameAtlas.Core.Tests;

/// <summary>#382: the app-wide sidebar. #384: the pages beside it.</summary>
public class AppSidebarTests
{
    [Fact]
    public void Pages_come_first_and_the_profile_is_last() =>
        Assert.Equal(["Home", "Library", "Apps", "For You", "Settings", "Profile"], AppSidebar.Items.Select(AppSidebar.Name));

    [Fact]
    public void The_first_four_pages_are_reachable_with_LB_and_RB()
    {
        var seen = new List<SidebarItem>();
        for (SidebarItem? at = SidebarItem.Home; at is { } page; at = AppSidebar.StepPage(page, +1)) seen.Add(page);
        Assert.Equal(AppSidebar.Items.Take(AppSidebar.TopItems), seen);
        for (SidebarItem? at = SidebarItem.ForYou; at is { } page; at = AppSidebar.StepPage(page, -1)) seen.Remove(page);
        Assert.Empty(seen);
        Assert.Null(AppSidebar.StepPage(SidebarItem.Settings, -1)); // Settings is opened from the sidebar only
    }

    [Fact]
    public void Moving_stops_at_both_ends()
    {
        Assert.Equal(0, AppSidebar.Move(0, -1));
        Assert.Equal(5, AppSidebar.Move(5, +1));
        Assert.Equal(3, AppSidebar.Move(4, -1));
    }

    [Fact]
    public void Everything_fits_the_boards_height()
    {
        var content = 2 * AppSidebar.Padding + 2 * AppSidebar.Glyph + 6 * AppSidebar.Item + 6 * AppSidebar.Gap;
        Assert.True(content <= DesignBoard.DesignHeight - AppSidebar.Top - AppSidebar.Bottom);
    }
}
