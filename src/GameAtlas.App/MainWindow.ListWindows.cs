using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.Navigation;

namespace GameAtlas.App;

/// <summary>#457: the sidebar's pages. #462: the hidden games. Both are a list in a window over Settings › Appearance.</summary>
public sealed partial class MainWindow
{
    private void InitListWindows()
    {
        ListWindow.Sound += sound => _services.Sounds.Play(sound);
        Settings.SidebarRequested += OpenSidebarWindow;
        Settings.HiddenGamesRequested += OpenHiddenGames;
    }

    private void OpenSidebarWindow()
    {
        var editor = new SidebarEditor(_settings.SidebarOrder, _settings.SidebarHidden);
        void Save() => _ = ChangeSettingsAsync(_settings with { SidebarOrder = editor.SavedOrder, SidebarHidden = editor.SavedHidden });
        SidebarItem? At(ListWindowRow? row) => row is not null && Enum.TryParse<SidebarItem>(row.Key, out var item) && AppSidebar.Movable.Contains(item) ? item : null;

        ListWindowRow Row(SidebarItem item) => new(item.ToString(), AppSidebar.Name(item), editor.IsHidden(item) ? "Hidden" : "Shown", item switch
        {
            SidebarItem.Library => "\uE8F1",
            SidebarItem.Apps => "\uE71D",
            _ => "\uE734",
        }, Dim: editor.IsHidden(item), Held: editor.Held == item, Grip: true);

        bool Act(GameAction action, ListWindowRow? row)
        {
            var sounds = _services.Sounds;
            if (editor.Held is not null)
            {
                switch (action)
                {
                    case GameAction.Up or GameAction.Down: sounds.Play(editor.Move(action == GameAction.Up ? -1 : 1) ? UiSound.Move : UiSound.Bump); break;
                    case GameAction.A or GameAction.X:
                        // With touch, a tap on another row drops it there.
                        if (At(row) is { } there && there != editor.Held) editor.MoveTo(editor.Order.ToList().IndexOf(there));
                        editor.Drop();
                        sounds.Play(UiSound.Confirm);
                        Save();
                        break;
                    case GameAction.B: sounds.Play(UiSound.Back); editor.Cancel(); break;
                }
                return true;
            }
            if (At(row) is not { } item) return false;
            if (action == GameAction.A) { sounds.Play(UiSound.Confirm); editor.Toggle(item); Save(); return true; }
            if (action == GameAction.X) { sounds.Play(UiSound.Open); editor.PickUp(item); return true; }
            return false;
        }

        _services.Sounds.Play(UiSound.Open);
        ListWindow.Open(new ListWindowContent("Sidebar", "Home is always first. Settings and your picture stay at the bottom.",
            () => [.. editor.Order.Select(Row)],
            row => editor.Held is not null ? [("B", "Cancel"), ("A", "Drop here")]
                : [("X", "Move"), ("B", "Close"), ("A", At(row) is { } item && editor.IsHidden(item) ? "Show" : "Hide")],
            Act));
    }

    private void OpenHiddenGames()
    {
        const string all = "all";
        IReadOnlyList<ListWindowRow> Rows()
        {
            var hidden = AllGames.Where(g => _settings.HiddenFromHome.Contains(g.Id)).OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase)
                .Select(g => new ListWindowRow(g.Id, g.Title, "Show", Game: g)).ToList();
            if (hidden.Count > 1) hidden.Add(new ListWindowRow(all, "Show all", Glyph: "\uE7B3"));
            return hidden;
        }

        bool Act(GameAction action, ListWindowRow? row)
        {
            if (action != GameAction.A || row is null) return false;
            _services.Sounds.Play(UiSound.Confirm);
            _ = ShowAgainAsync(row.Key == all ? null : row.Key);
            if (Rows().Count == 0) ListWindow.Close();
            return true;
        }

        if (Rows().Count == 0) { _services.Sounds.Play(UiSound.Bump); return; }
        _services.Sounds.Play(UiSound.Open);
        ListWindow.Open(new ListWindowContent("Hidden games", "Not on Home or For You, always in the Library.", Rows,
            row => [("B", "Close"), ("A", row?.Key == all ? "Show all" : "Show")], Act));
    }

    /// <summary>Back on Home and For You: one game, or every one (null).</summary>
    private async Task ShowAgainAsync(string? id)
    {
        var saved = ChangeSettingsAsync(_settings with { HiddenFromHome = id is null ? [] : [.. _settings.HiddenFromHome.Where(h => h != id)] });
        RefreshHomeRow();
        RefreshAnalytics();
        await saved;
    }
}
