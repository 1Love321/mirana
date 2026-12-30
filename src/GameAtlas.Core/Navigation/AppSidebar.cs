namespace GameAtlas.Core.Navigation;

/// <summary>#382: what the sidebar holds, top to bottom. The first five are pages; the profile picture is an action.</summary>
public enum SidebarItem { Home, Library, Apps, ForYou, Settings, Profile }

/// <summary>
/// #382: the sidebar on every main page: its order and its sizes in design px. Always icons only, with 56 px on every
/// side. The first four sit at the top, Settings and the profile picture at the bottom.
/// </summary>
public static class AppSidebar
{
    public const double Width = 128, Item = 96, Icon = 40, Gap = 12, Padding = 18, Glyph = 45;
    /// <summary>From the window's top, and from its bottom: the 96 px the prompts take, then the same 56.</summary>
    public const double Top = PageSides.Space, Bottom = 96 + PageSides.Space;

    public static readonly IReadOnlyList<SidebarItem> Items =
        [SidebarItem.Home, SidebarItem.Library, SidebarItem.Apps, SidebarItem.ForYou, SidebarItem.Settings, SidebarItem.Profile];

    /// <summary>How many of <see cref="Items"/> are at the top.</summary>
    public const int TopItems = 4;

    public static string Name(SidebarItem item) => item == SidebarItem.ForYou ? "For You" : item.ToString();

    /// <summary>What the prompt calls opening it.</summary>
    public static string Opens(SidebarItem item) => $"Open {Name(item)}";

    /// <summary>LB/RB: the page before or after, among the first four; null at either end and on Settings.</summary>
    public static SidebarItem? StepPage(SidebarItem page, int by)
    {
        var next = (int)page + by;
        return page > SidebarItem.ForYou || next < 0 || next > (int)SidebarItem.ForYou ? null : (SidebarItem)next;
    }

    /// <summary>▲▼ with the focus in the sidebar: stops at either end.</summary>
    public static int Move(int index, int by) => Math.Clamp(index + by, 0, Items.Count - 1);
}
