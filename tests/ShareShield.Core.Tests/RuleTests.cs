using ShareShield.Core;

namespace ShareShield.Core.Tests;

/// <summary>One group of tests for each safety rule in the design.</summary>
public class RuleTests
{
    private static readonly PixelRect Monitor = new(0, 0, 1920, 1080);

    private static WindowKey Key(int handle, uint pid = 10, long start = 100) => new(handle, pid, start);

    private static DesktopWindow Window(int handle, uint pid = 10, PixelRect? bounds = null) =>
        new(Key(handle, pid), bounds ?? new PixelRect(100, 100, 800, 600)) { ThreadId = pid + 1000 };

    private static DesktopWindow Menu(int handle, int owner, uint pid = 10) =>
        Window(handle, pid, new PixelRect(150, 150, 200, 300)) with { Owner = owner, HasPopupStyle = true, ClassName = PopupRules.MenuClass };

    private static DesktopSnapshot Desktop(nint foreground, params DesktopWindow[] topToBottom) => new(topToBottom, foreground, [Monitor]);

    private static StageModel ModelWith(params int[] handles)
    {
        var model = new StageModel();
        foreach (int h in handles) model.Select(Key(h));
        return model;
    }

    private static nint[] Drawn(StageFrame frame) => [.. frame.BottomToTop.Select(p => p.Key.Handle)];

    // Rule 1: a new window is always off the stage.

    [Fact]
    public void Nothing_is_on_the_stage_at_first() =>
        Assert.Empty(new StageModel().Compose(Desktop(1, Window(1), Window(2))).BottomToTop);

    [Fact]
    public void New_window_of_a_selected_program_stays_off()
    {
        var model = ModelWith(1);
        Assert.Equal([1], Drawn(model.Compose(Desktop(2, Window(2), Window(1)))));
    }

    [Fact]
    public void Owned_dialog_stays_off()
    {
        var dialog = Window(2) with { Owner = 1, HasPopupStyle = true, HasCaption = true };
        Assert.Equal([1], Drawn(ModelWith(1).Compose(Desktop(2, dialog, Window(1)))));
    }

    // Rule 2: only menus that certainly belong to a selected window.

    [Fact]
    public void Menu_of_a_selected_window_is_shown_on_top() =>
        Assert.Equal([1, 5], Drawn(ModelWith(1).Compose(Desktop(1, Menu(5, 1), Window(1)))));

    [Fact]
    public void Menu_without_owner_is_accepted_only_when_windows_names_its_window()
    {
        var known = Menu(5, 0) with { MenuOwner = 1 };
        Assert.Equal([1, 5], Drawn(ModelWith(1).Compose(Desktop(1, known, Window(1)))));
        Assert.Equal([1], Drawn(ModelWith(1).Compose(Desktop(1, Menu(5, 0), Window(1)))));
    }

    public static TheoryData<string, DesktopWindow> DoubtfulPopups() => new()
    {
        { "menu of another window", Menu(5, 2) },
        { "other process", Menu(5, 1, pid: 11) },
        { "restarted process", Menu(5, 1) with { Key = Key(5, 10, 999) } },
        { "other thread", Menu(5, 1) with { ThreadId = 7 } },
        { "has a caption", Menu(5, 1) with { HasCaption = true } },
        { "can be resized", Menu(5, 1) with { HasSizingBorder = true } },
        { "has a taskbar button", Menu(5, 1) with { ForcesTaskbarButton = true } },
        { "not a popup", Menu(5, 1) with { HasPopupStyle = false } },
        { "far away like a toast", Menu(5, 1) with { Bounds = new PixelRect(1500, 900, 300, 100) } },
        { "hidden", Menu(5, 1) with { IsVisible = false } },
    };

    [Theory, MemberData(nameof(DoubtfulPopups))]
    public void Doubtful_popup_stays_off(string why, DesktopWindow popup)
    {
        var frame = ModelWith(1).Compose(Desktop(1, popup, Window(1)));
        Assert.True(Drawn(frame).SequenceEqual(new nint[] { 1 }), why);
    }

    [Fact]
    public void Bubble_over_an_inactive_window_stays_off() =>
        Assert.Equal([1], Drawn(ModelWith(1).Compose(Desktop(99, Menu(5, 1), Window(1)))));

    [Fact]
    public void Menu_disappears_with_its_window()
    {
        var minimised = Window(1) with { IsMinimized = true };
        Assert.Empty(ModelWith(1).Compose(Desktop(1, Menu(5, 1), minimised)).BottomToTop);
    }

    // Rule 3: remembered programs are only suggested.

    [Fact]
    public void Remembered_program_is_suggested_first_but_not_selected()
    {
        var list = StageList.Arrange<Item>([new("a", "notes"), new("b", "slides"), new("c", "mail")], i => i.Program, _ => false, ["SLIDES"]);
        Assert.Empty(list.OnStage);
        Assert.Equal(["b", "a", "c"], list.OffStage.Select(e => e.Item.Title));
        Assert.Equal([true, false, false], list.OffStage.Select(e => e.IsSuggested));
    }

    private sealed record Item(string Title, string Program);

    // Rule 4: a window is its handle, process and process start time together.

    [Theory]
    [InlineData(1, 11, 100)]
    [InlineData(1, 10, 101)]
    [InlineData(2, 10, 100)]
    public void Reused_handle_is_a_different_window(int handle, uint pid, long start)
    {
        var model = ModelWith(1);
        var stranger = Window(1) with { Key = Key(handle, pid, start) };
        Assert.Empty(model.Compose(Desktop(1, stranger)).BottomToTop);
        Assert.Equal([Key(1)], model.DropClosed(Desktop(1, stranger)));
        Assert.Empty(model.Selected);
    }

    [Fact]
    public void Window_without_a_process_cannot_be_selected() => Assert.False(new StageModel().Select(new WindowKey(1, 0, 0)));

    // Rule 5: closed windows vanish, minimised windows leave an empty place.

    [Fact]
    public void Closed_window_is_forgotten_even_if_the_handle_returns()
    {
        var model = ModelWith(1, 2);
        Assert.Equal([Key(1)], model.DropClosed(Desktop(2, Window(2))));
        Assert.Equal([2], Drawn(model.Compose(Desktop(1, Window(1), Window(2)))));
    }

    [Fact]
    public void Minimised_window_is_not_drawn_but_stays_selected()
    {
        var model = ModelWith(1);
        var desktop = Desktop(0, Window(1) with { IsMinimized = true });
        Assert.Empty(model.DropClosed(desktop));
        Assert.Empty(model.Compose(desktop).BottomToTop);
        Assert.Equal([1], Drawn(model.Compose(Desktop(1, Window(1)))));
    }

    [Fact]
    public void Window_on_another_virtual_desktop_is_not_drawn() =>
        Assert.Empty(ModelWith(1).Compose(Desktop(0, Window(1) with { IsVisible = false })).BottomToTop);

    // Rule 6: every problem lowers the curtain and it stays down.

    [Theory]
    [InlineData(CurtainReason.SessionLocked)]
    [InlineData(CurtainReason.Suspended)]
    [InlineData(CurtainReason.GraphicsLost)]
    [InlineData(CurtainReason.CaptureFailed)]
    public void Trouble_lowers_the_curtain_until_it_is_lifted(CurtainReason reason)
    {
        var model = ModelWith(1);
        model.LowerCurtain(reason);
        for (int i = 0; i < 3; i++)
        {
            var frame = model.Compose(Desktop(1, Menu(5, 1), Window(1)));
            Assert.Equal(reason, frame.Curtain);
            Assert.Empty(frame.BottomToTop);
        }
        model.LiftCurtain();
        Assert.Equal([1], Drawn(model.Compose(Desktop(1, Window(1)))));
    }

    [Fact]
    public void Trouble_replaces_the_manual_reason_but_not_the_other_way_round()
    {
        var model = new StageModel();
        model.LowerCurtain(CurtainReason.Manual);
        model.LowerCurtain(CurtainReason.GraphicsLost);
        model.LowerCurtain(CurtainReason.Manual);
        Assert.Equal(CurtainReason.GraphicsLost, model.Curtain);
    }

    // Rule 7: a fresh start has nothing selected. Settings have no place to store windows.

    [Fact]
    public void Settings_never_store_a_selection()
    {
        Assert.Empty(new StageModel().Selected);
        string json = new AppSettings { RememberPrograms = true, RememberedPrograms = ["slides"] }.ToJson();
        Assert.DoesNotContain("handle", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("selected", json, StringComparison.OrdinalIgnoreCase);
    }

    // Rule 8: the curtain wins over everything. Its speed is measured by StageLab.

    [Fact]
    public void Curtain_hides_every_window_in_every_layout()
    {
        foreach (var layout in Enum.GetValues<LayoutMode>())
        {
            var model = ModelWith(1, 2);
            model.Layout = layout;
            model.LowerCurtain(CurtainReason.Manual);
            model.Select(Key(3));
            Assert.Empty(model.Compose(Desktop(1, Menu(5, 1), Window(1), Window(2), Window(3))).BottomToTop);
        }
    }
}
