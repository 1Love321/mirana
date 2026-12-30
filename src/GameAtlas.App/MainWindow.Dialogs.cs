using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace GameAtlas.App;

/// <summary>The yes/no dialog every page shares, and the swipe from the right edge that opens Game options.</summary>
public sealed partial class MainWindow
{
    private Game? _lastLaunched;

    /// <summary>
    /// #463: Windows draws a dialog over the window, outside the board, so it's scaled the same here. Its text is at least
    /// the smallest size, its title in the app's font.
    /// </summary>
    private static ContentDialog Fitted(ContentDialog dialog)
    {
        dialog.FontFamily = TypeScale.UiFont;
        if (dialog.Title is string title)
        {
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(dialog, title);
            dialog.Title = new TextBlock { Text = title, FontFamily = TypeScale.TitleFont, FontSize = TypeScale.Scaled(24), TextWrapping = TextWrapping.Wrap };
        }
        foreach (var t in dialog.Content switch
        {
            TextBlock only => [only],
            Panel panel => panel.Children.OfType<TextBlock>().ToArray(),
            _ => Array.Empty<TextBlock>(),
        })
        {
            t.FontFamily = TypeScale.UiFont;
            t.FontSize = TypeScale.Scaled(20);
        }
        dialog.Opened += (_, _) =>
        {
            var zoom = (float)PageLayout.Board.Zoom;
            dialog.CenterPoint = new System.Numerics.Vector3((float)dialog.ActualWidth / 2, (float)dialog.ActualHeight / 2, 0);
            dialog.Scale = new System.Numerics.Vector3(zoom, zoom, 1);
        };
        return dialog;
    }

    private async Task<bool> ConfirmAsync(string title, string text, string primary, string close = "Cancel")
    {
        if (_dialog is not null) return false;
        _dialog = new ContentDialog
        {
            XamlRoot = Shell.XamlRoot,
            Title = title,
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 },
            PrimaryButtonText = primary,
            CloseButtonText = close,
            DefaultButton = ContentDialogButton.Close,
        };
        try { return await Fitted(_dialog).ShowAsync() == ContentDialogResult.Primary; }
        catch (Exception) { return false; }
        finally
        {
            _dialog = null;
            Shell.Focus(FocusState.Programmatic);
        }
    }

    /// <summary>Touch: a swipe in from the right edge opens Game options for the highlighted game, as X does.</summary>
    private void Edge_ManipulationCompleted(object sender, ManipulationCompletedRoutedEventArgs e)
    {
        if (_launching || e.Cumulative.Translation.X >= -40) return;
        if ((_current switch { HomeView => Home.Selected, LibraryView => Library.Selected, _ => null }) is not { } game) return;
        _services.Sounds.Play(UiSound.Open);
        OpenGameOptions(game);
    }
}
