using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Threading;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V35 #342c (Digital Groceries' second mockup, 17 Dec 2026, an approximation; "Yes the screens should show the current chosen
/// action"; "When a switch is Off, the screen shows 'OFF'"): titles "Long press Pen button" / "Double press Pen button", a small green
/// screen beside each switch, the action box with Change… and Default in one sunken frame, Default at its right edge.</summary>
public class PenCardScreensTests
{
    private static readonly AuxBinding VolumeDown =
        new(AuxKind.Keyboard, new AuxCombo(false, false, false, "VolumeDown"), AuxKeyBinding.None, AuxKeyBinding.None);

    private static (PenSwitchCard Card, PenSwitchRowViewModel Row, Window W) Open(AuxBinding longPress, bool longOn, AuxBinding dbl, bool dblOn,
        PenSwitchRowViewModel? given = null)
    {
        var row = given ?? new PenSwitchRowViewModel(PenSwitchKind.PenButton, 1, null, true,
            (_, _, _) => Task.CompletedTask, _ => Task.CompletedTask);
        row.ChooseDoublePressAsync = _ => Task.CompletedTask;
        row.ChooseLongPressAsync = _ => Task.CompletedTask;
        row.ShowPresses(longPress, longOn, dbl, dblOn);
        row.RefreshDoublePress();
        var card = new PenSwitchCard { DataContext = row, Shout = true };
        var w = new Window { Content = card, Width = 420, Height = 700 }; w.Show();
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        return (card, row, w);
    }

    [AvaloniaFact]
    public void The_screens_show_the_chosen_actions_or_OFF()
    {
        using var mac = UiPlatform.PretendMac();
        var (card, row, w) = Open(AuxBinding.OnScreenKeyboard, true, AuxBinding.Unbound, false);
        Assert.Equal("Long press Pen button", card.FindControl<TextBlock>("LongPressHeadingText")!.Text);
        Assert.Equal("Double press Pen button", card.FindControl<TextBlock>("DoublePressText")!.Text);
        Assert.Equal("Floating keyboard", card.FindControl<TextBlock>("LongPressScreenText")!.Text);
        Assert.Equal("OFF", card.FindControl<TextBlock>("DoublePressScreenText")!.Text);

        row.LongPressOn = false;   // the user turns it Off: the screen says OFF, the action is kept
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("OFF", card.FindControl<TextBlock>("LongPressScreenText")!.Text);
        Assert.Equal(AuxKind.OnScreenKeyboard, row.LongPress.Kind);

        row.ShowPresses(AuxBinding.OnScreenKeyboard, true, VolumeDown, true);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Floating keyboard", card.FindControl<TextBlock>("LongPressScreenText")!.Text);
        Assert.Equal(AuxKeyBinding.Describe(VolumeDown), card.FindControl<TextBlock>("DoublePressScreenText")!.Text);
        w.Close();
    }

    [AvaloniaFact]
    public void Each_screen_sits_right_of_its_switch_and_button()
    {
        using var mac = UiPlatform.PretendMac();
        var (card, _, w) = Open(AuxBinding.OnScreenKeyboard, true, AuxBinding.Unbound, false);
        Point P(Control c) => c.TranslatePoint(new Point(0, 0), w)!.Value;
        foreach (var (screen, button) in new[] { ("LongPressScreenBox", "BtnLongPress"), ("DoublePressScreenBox", "BtnDoublePress") })
        {
            var s = card.FindControl<Border>(screen)!; var b = card.FindControl<Button>(button)!;
            Assert.True(s.IsEffectivelyVisible);
            Assert.True(P(s).X >= P(b).X + b.Bounds.Width, $"{screen} is not right of {button}");
            // round 2 (Digital Groceries' guides): both screens start 120 from the card's left and end at 246
            Assert.Equal(120, P(s).X - P(card).X, 1);
            Assert.Equal(246, P(s).X - P(card).X + s.Bounds.Width, 1);
        }
        w.Close();
    }

    [AvaloniaFact]
    public void The_action_box_and_its_buttons_share_one_sunken_frame_with_Default_at_the_right()
    {
        using var mac = UiPlatform.PretendMac();
        var (card, _, w) = Open(AuxBinding.Unbound, false, AuxBinding.Unbound, false);
        var panel = card.FindControl<Border>("ActionPanel")!;
        Assert.True(panel.Classes.Contains("actionPanel"));
        Assert.True(panel.BoxShadow.Count > 0);
        Point P(Control c) => c.TranslatePoint(new Point(0, 0), w)!.Value;
        var box = card.FindControl<Border>("ValueBox")!; var change = card.FindControl<Button>("BtnChange")!; var def = card.FindControl<Button>("BtnDefault")!;
        Assert.True(def.IsEffectivelyVisible);
        foreach (Control c in new Control[] { box, change, def })
            Assert.True(P(c).Y >= P(panel).Y && P(c).Y + c.Bounds.Height <= P(panel).Y + panel.Bounds.Height, $"{c.Name} is outside the frame");
        Assert.Equal(HorizontalAlignment.Right, def.HorizontalAlignment);
        Assert.True(System.Math.Abs((P(def).X + def.Bounds.Width) - (P(box).X + box.Bounds.Width)) <= 1, "Default does not end where the box ends");
        Assert.Equal(246, P(panel).X - P(card).X + panel.Bounds.Width, 1);   // round 2: the frame ends on the screens' right line
        w.Close();
    }

    /// <summary>V35 #342c-3 (the owner, test build 3a2: "A whole button is missing"; "Make it permanent now"): Default is on
    /// every pen-button card in the same place; on its default it is greyed out with the tip "Already on its default".</summary>
    [AvaloniaFact]
    public void Default_is_always_there_and_greyed_out_on_its_default()
    {
        using var mac = UiPlatform.PretendMac();
        var (changed, _, w1) = Open(AuxBinding.OnScreenKeyboard, true, AuxBinding.Unbound, false);
        Point P(Control c, Window w) => c.TranslatePoint(new Point(0, 0), w)!.Value;
        var d1 = changed.FindControl<Button>("BtnDefault")!;
        var x1 = P(d1, w1).X - P(changed, w1).X; var y1 = P(d1, w1).Y - P(changed.FindControl<Border>("ActionPanel")!, w1).Y;
        w1.Close();
        var row = new PenSwitchRowViewModel(PenSwitchKind.PenButton, 1, PenSwitchBinding.MakeAdaptiveBinding(PenSwitchKind.PenButton, 1),
            true, (_, _, _) => Task.CompletedTask, _ => Task.CompletedTask);
        Assert.True(row.IsOnDefault);
        var (onDefault, _, w2) = Open(AuxBinding.Unbound, false, AuxBinding.Unbound, false, row);
        var d2 = onDefault.FindControl<Button>("BtnDefault")!;
        Assert.True(d2.IsEffectivelyVisible, "Default is hidden on a button already on its default");
        Assert.False(d2.IsEffectivelyEnabled, "Default is not greyed out on its default");
        Assert.Equal("Already on its default", ToolTip.GetTip(d2));
        Assert.True(ToolTip.GetShowOnDisabled(d2));
        Assert.Equal(x1, P(d2, w2).X - P(onDefault, w2).X, 1);
        Assert.Equal(y1, P(d2, w2).Y - P(onDefault.FindControl<Border>("ActionPanel")!, w2).Y, 1);
        w2.Close();
    }

    [AvaloniaFact]
    public void Elsewhere_the_card_has_no_frame()
    {
        using var mac = UiPlatform.PretendMac();
        var row = new PenSwitchRowViewModel(PenSwitchKind.PenButton, 1, null, true,
            (_, _, _) => Task.CompletedTask, _ => Task.CompletedTask);
        var card = new PenSwitchCard { DataContext = row };
        var w = new Window { Content = card, Width = 420, Height = 700 }; w.Show(); Dispatcher.UIThread.RunJobs();
        Assert.False(card.FindControl<Border>("ActionPanel")!.Classes.Contains("actionPanel"));
        Assert.Equal(HorizontalAlignment.Left, card.FindControl<Button>("BtnDefault")!.HorizontalAlignment);
        w.Close();
    }
}

/// <summary>V35 #342c: OFF fits its small screen on one line in every language (OpenGrok's words, 17 Dec 2026).</summary>
[Collection(nameof(LanguageSwitchCollection))]
public class PenCardScreenOffFitsTests
{
    [AvaloniaFact]
    public void OFF_fits_on_one_line_in_every_language()
    {
        using var mac = UiPlatform.PretendMac();
        try
        {
            foreach (var lang in Localizer.Languages.Select(l => l.Code).Where(c => c != Localizer.SystemCode))
            {
                Localizer.SetPreference(lang);
                var row = new PenSwitchRowViewModel(PenSwitchKind.PenButton, 1, null, true, (_, _, _) => Task.CompletedTask, _ => Task.CompletedTask);
                row.ChooseDoublePressAsync = _ => Task.CompletedTask; row.ChooseLongPressAsync = _ => Task.CompletedTask;
                row.ShowPresses(AuxBinding.Unbound, false, AuxBinding.Unbound, false); row.RefreshDoublePress();
                var card = new PenSwitchCard { DataContext = row, Shout = true };
                var w = new Window { Content = card, Width = 420, Height = 700 }; w.Show();
                for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
                var t = card.FindControl<TextBlock>("LongPressScreenText")!;
                Assert.Equal(PenSwitchRowViewModel.ScreenOffText, t.Text);
                var lines = t.TextLayout.TextLines.Count;
                Assert.True(lines == 1 && !t.TextLayout.TextLines[0].HasCollapsed, $"{lang}: '{t.Text}' does not fit one line");
                w.Close();
            }
        }
        finally { Localizer.SetPreference("en"); }
    }
}
