namespace GameAtlas.App.Services;

/// <summary>A full-screen view that receives controller actions while it is shown.</summary>
public interface IInputView
{
    void OnAction(GameAction action);
    void OnShown();
}

/// <summary>#448: a page whose focused game has the short menu on ☰.</summary>
public interface IGameMenuPage
{
    /// <summary>The focused game; null while something else has the focus.</summary>
    GameAtlas.Core.Models.Game? MenuGame { get; }
}
