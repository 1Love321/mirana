using GameAtlas.App.Services;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Views;

/// <summary>Game options' pages: the main list, and Add to collection (#372).</summary>
public sealed partial class GameOptionsView
{
    private enum Page { Main, Collections }

    private Page _page = Page.Main;

    private void ShowPage(Page page, bool resetFocus)
    {
        var left = _page;
        _page = page;
        Hints.SetHints(page == Page.Collections ? [("A", "Add or remove"), ("B", "Back")] : MainHints);
        if (_game is { } game) ShowHeader(game);
        Rebuild(resetFocus);
        if (page == Page.Main && left != Page.Main) List.FocusKey("collections");
    }

    /// <summary>B inside a sub-page goes back; true when it did.</summary>
    private bool BackFromPage()
    {
        if (_page == Page.Main) return false;
        App.Services.Sounds.Play(UiSound.Back);
        ShowPage(Page.Main, resetFocus: false);
        return true;
    }

    private string Overline() => _page == Page.Collections ? "Add to collection" : "";
}
