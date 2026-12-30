using GameAtlas.Core.FrameGen;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.InGame;

/// <summary>
/// #370: a running game's Lossless Scaling rows (<see cref="ImprovementsModel"/>) under two headings, for the pause
/// screen. Each change is the game's profile at once.
/// </summary>
public static class DrawerImprovements
{
    public const string FrameGeneration = "Frame generation", Scaling = "Scaling";

    public static IReadOnlyList<(string Section, ImprovementRow Row)> Rows(ImprovementsModel model) =>
        model.Rows.Select(r => (r.Id is ImprovementsModel.FrameGenId or ImprovementsModel.ModeId or ImprovementsModel.MultiplierId or ImprovementsModel.TargetId
                or ImprovementsModel.FlowId or ImprovementsModel.PerformanceId ? FrameGeneration : Scaling, r)).ToList();

    /// <summary>
    /// The line at the bottom. A program from Other platforms runs many games, and Lossless Scaling knows it by its
    /// program, so its settings are shared.
    /// </summary>
    public static string Footer(Game game) => (game.Other is { IsAdded: false } o
        ? $"Shared by every game that opens with {o.ProgramName}." : "This game only.") + " A change may flicker the screen for a moment.";

    /// <summary>What's stored for a change: the values, keeping the anti-cheat answer and delay the player set in Game options.</summary>
    public static FrameGenSettings ToStore(ImprovementsModel model, FrameGenSettings? previous) => model.Current with
    {
        AntiCheat = previous?.AntiCheat ?? AntiCheatSetting.Auto,
        AutoScaleDelay = previous?.AutoScaleDelay ?? model.Current.AutoScaleDelay,
    };
}
