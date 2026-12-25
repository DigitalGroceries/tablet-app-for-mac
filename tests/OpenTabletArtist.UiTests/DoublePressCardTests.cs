using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V35 #342 (jhalmos, Reddit): each pen button card has a Double press line and button.</summary>
public class DoublePressCardTests
{
    private static PenSwitchRowViewModel Row(int button, AuxBinding? own = null, AuxBinding? second = null)
    {
        var store = own == null ? null : AuxKeyBinding.MakeBinding(own);
        var row = new PenSwitchRowViewModel(PenSwitchKind.PenButton, button, store, true, (_, _, _) => Task.CompletedTask,
            _ => Task.CompletedTask);
        row.ShowPresses(AuxBinding.Unbound, false, second ?? AuxBinding.Unbound, second != null);
        row.ChooseDoublePressAsync = _ => Task.CompletedTask;
        row.ChooseLongPressAsync = _ => Task.CompletedTask;
        row.RefreshDoublePress();
        return row;
    }

    [AvaloniaFact]
    public void A_pen_button_card_shows_Double_press_Off_and_its_button()
    {
        // V35 #342b (Digital Groceries' own mockup, 17 Dec 2026): "Double press button", an Off / On switch, "Double press…"; the same
        // for the long press, above the action box.
        using var mac = UiPlatform.PretendMac();
        var card = new PenSwitchCard { DataContext = Row(1), Shout = true };
        var w = new Window { Content = card, Width = 400, Height = 600 }; w.Show(); Dispatcher.UIThread.RunJobs();
        Assert.True(card.FindControl<StackPanel>("DoublePressRow")!.IsEffectivelyVisible);
        Assert.Equal("Double press Pen button", card.FindControl<TextBlock>("DoublePressText")!.Text);   // V35 #342c
        Assert.False(card.FindControl<ToggleSwitch>("DoublePressSwitch")!.IsChecked);
        Assert.Equal("Double press…", card.FindControl<TextBlock>("BtnDoublePressText")!.Text);
        Assert.True(card.FindControl<StackPanel>("LongPressPart")!.IsEffectivelyVisible);
        Assert.Equal("Long press Pen button", card.FindControl<TextBlock>("LongPressHeadingText")!.Text);   // V35 #342c
        Assert.False(card.FindControl<ToggleSwitch>("LongPressSwitch")!.IsChecked);
        Assert.Equal("Long press…", card.FindControl<TextBlock>("BtnLongPressText")!.Text);
        double Y(Control c) => c.TranslatePoint(new Avalonia.Point(0, 0), w)!.Value.Y;
        Assert.True(Y(card.FindControl<StackPanel>("LongPressPart")!) < Y(card.FindControl<Border>("ValueBox")!));
        Assert.True(Y(card.FindControl<Border>("ValueBox")!) < Y(card.FindControl<StackPanel>("DoublePressRow")!));
        Assert.False(card.FindControl<TextBlock>("ShoutHeading")!.IsVisible);   // no BUTTON heading
        w.Close();
    }

    [AvaloniaFact]
    public void A_switch_set_by_the_page_does_not_apply_anything()
    {
        using var mac = UiPlatform.PretendMac();
        var row = Row(1);
        int applied = 0;
        row.SetDoublePressOnAsync = (_, _) => { applied++; return Task.CompletedTask; };
        row.ShowPresses(AuxBinding.OnScreenKeyboard, true, AuxBinding.Unbound, false);
        Assert.Equal(0, applied);
        Assert.True(row.LongPressOn);
        row.DoublePressOn = true;   // the user flips it
        Assert.Equal(1, applied);
    }

    [AvaloniaFact]
    public void A_set_second_action_is_named()
    {
        using var mac = UiPlatform.PretendMac();
        var row = Row(2, second: AuxBinding.OpenApp("/Applications/Safari.app"));
        Assert.Equal("Double press: Open Safari", row.DoublePressLabel);
    }

    [AvaloniaFact]
    public void The_radial_menu_button_has_a_Double_press_too()
    {
        // V35 #342b (decided with Grok Bot, 17 Dec 2026, Digital Groceries: "Ask Grok and decide"): any button can be the radial menu;
        // its Double press switch shows, and On replaces the colour-palette double press for that button.
        using var mac = UiPlatform.PretendMac();
        Assert.True(Row(2, own: AuxBinding.RadialMenu(null)).ShowDoublePress);
    }

    [AvaloniaFact]
    public void The_eraser_has_no_Double_press()
    {
        using var mac = UiPlatform.PretendMac();
        var eraser = new PenSwitchRowViewModel(PenSwitchKind.Eraser, 1, null, true, (_, _, _) => Task.CompletedTask, _ => Task.CompletedTask)
        { ChooseDoublePressAsync = _ => Task.CompletedTask };
        eraser.RefreshDoublePress();
        Assert.False(eraser.ShowDoublePress);
    }

    [AvaloniaFact]
    // V36 item 71: the pen's double press and long press windows no longer use this scope (they offer the Radial menu now);
    // the scope itself stays for places that can only keep keys.
    public void The_no_radial_scope_hides_the_Radial_menu_tab()
    {
        using (BindingEditorContext.NoRadialScope())
        {
            var vm = new BindingEditorViewModel(AuxBinding.Unbound, "Pen button 1 · double press");
            Assert.False(vm.ShowRadialTab);
            Assert.True(vm.ShowAppTab);
        }
        Assert.True(new BindingEditorViewModel(AuxBinding.Unbound, "Pen button 1").ShowRadialTab);
    }
}
