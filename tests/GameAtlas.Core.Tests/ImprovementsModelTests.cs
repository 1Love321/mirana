using GameAtlas.Core.FrameGen;

namespace GameAtlas.Core.Tests;

/// <summary>#168: a running game's Lossless Scaling rows and profile, for the pause screen. #169: what can stand in their way.</summary>
public class ImprovementsModelTests
{
    private static FrameGenSettings OnAt2 => new() { State = FrameGenState.On, Multiplier = 2 };

    [Fact]
    public void A_game_without_a_profile_shows_the_defaults()
    {
        var m = new ImprovementsModel("Tidewright", saved: null, antiCheat: false);
        Assert.Null(m.Saved);
        Assert.Equal(FrameGenState.Off, m.Current.State);
    }

    [Fact]
    public void Rows_come_in_the_mockup_order_and_dim_below_frame_generation_when_off()
    {
        var m = new ImprovementsModel("Tidewright", null, false);
        Assert.Equal(["framegen", "mode", "multiplier", "flow", "performance", "scaling"], m.Rows.Select(r => r.Id));
        Assert.All(m.Rows.Skip(1).Take(5), r => Assert.True(r.Dimmed));
        Assert.False(m.Rows[0].Dimmed);
    }

    [Fact]
    public void A_turns_frame_generation_on_and_the_stored_values_become_the_profile()
    {
        var m = new ImprovementsModel("Ashen Meridian", null, false);
        Assert.Equal(ImprovementPress.Changed, m.Press(ImprovementsModel.FrameGenId));
        Assert.Null(m.Saved);
        m.MarkSaved(m.Current);
        Assert.Equal(m.Current, m.Saved);
        Assert.True(m.Saved!.IsOn);
    }

    [Fact]
    public void Adaptive_puts_target_fps_in_the_multiplier_row_position()
    {
        var m = new ImprovementsModel("Ashen Meridian", OnAt2, false);
        Assert.True(m.Adjust(ImprovementsModel.ModeId, +1));
        var ids = m.Rows.Select(r => r.Id).ToList();
        Assert.Equal(2, ids.IndexOf("target"));
        Assert.DoesNotContain("multiplier", ids);
        Assert.Equal("60", m.Rows[2].Value);
        Assert.True(m.Adjust(ImprovementsModel.TargetId, +1));
        Assert.Equal(72, m.Current.AdaptiveTargetFps);
    }

    [Fact]
    public void Values_step_inside_their_ranges()
    {
        var m = new ImprovementsModel("G", OnAt2, false);
        Assert.False(m.Adjust(ImprovementsModel.MultiplierId, -1));
        Assert.True(m.Adjust(ImprovementsModel.MultiplierId, +1));
        Assert.True(m.Adjust(ImprovementsModel.MultiplierId, +1));
        Assert.False(m.Adjust(ImprovementsModel.MultiplierId, +1));
        Assert.Equal(4, m.Current.Multiplier);
        Assert.False(m.Adjust(ImprovementsModel.FlowId, +1));
        Assert.True(m.Adjust(ImprovementsModel.FlowId, -1));
        Assert.Equal(95, m.Current.FlowScale);
    }

    [Fact]
    public void Anti_cheat_games_need_A_held_to_turn_on()
    {
        var m = new ImprovementsModel("Vanguard Run", null, antiCheat: true);
        Assert.Equal("Hold A", m.Rows[0].Value);
        Assert.True(m.Rows[0].HoldToTurnOn);
        Assert.Equal(ImprovementPress.NeedsHold, m.Press(ImprovementsModel.FrameGenId));
        Assert.False(m.Adjust(ImprovementsModel.FrameGenId, +1));
        Assert.True(m.ConfirmHold());
        Assert.True(m.Current.IsOn);
        // Off again goes back behind the hold.
        m.Press(ImprovementsModel.FrameGenId);
        Assert.Equal(FrameGenState.NotRecommended, m.Current.State);
    }

    [Fact]
    public void Read_only_changes_nothing_but_on_off()
    {
        var m = new ImprovementsModel("G", OnAt2, false, readOnly: true);
        Assert.False(m.Adjust(ImprovementsModel.MultiplierId, +1));
        // #202: On/Off is LS's Scale hotkey, which writes nothing, so it still works.
        Assert.Equal(ImprovementPress.Changed, m.Press(ImprovementsModel.FrameGenId));
    }

    private static ImprovementFacts Ready => new(LsAvailability.Ready, false, "3.2.2.0", null, true);

    [Fact]
    public void States_resolve_in_priority_order()
    {
        Assert.Equal(ImprovementState.Controls, ImprovementStates.Resolve(Ready).State);
        Assert.Equal(ImprovementState.NeedsSetup, ImprovementStates.Resolve(Ready with { Availability = LsAvailability.SetupNeeded }).State);
        Assert.Equal(ImprovementState.SettingsDamaged, ImprovementStates.Resolve(Ready with { SettingsDamaged = true }).State);
        Assert.Equal(ImprovementState.UserProfile, ImprovementStates.Resolve(Ready with { UserProfileName = "Ally 60" }).State);
        Assert.Equal(ImprovementState.ExeUnknown, ImprovementStates.Resolve(Ready with { ExeKnown = false }).State);
    }

    [Fact]
    public void Not_installed_shows_no_rows_and_unsupported_shows_them_read_only()
    {
        var n = ImprovementStates.Resolve(Ready with { Availability = LsAvailability.NotInstalled });
        Assert.Equal(ImprovementState.NotInstalled, n.State);
        Assert.False(n.ShowsControls);
        Assert.DoesNotContain("Steam", n.Text);

        var u = ImprovementStates.Resolve(Ready with { Availability = LsAvailability.UnsupportedVersion, LsVersion = "3.3.0.0" });
        Assert.Equal(ImprovementState.UnsupportedVersion, u.State);
        Assert.True(u.ShowsControls);
        Assert.Contains("3.3.0.0", u.Text);
    }
}
