using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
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
        row.DoublePress = second ?? AuxBinding.Unbound;
        row.ChooseDoublePressAsync = _ => Task.CompletedTask;
        row.RefreshDoublePress();
        return row;
    }

    [AvaloniaFact]
    public void A_pen_button_card_shows_Double_press_Off_and_its_button()
    {
        using var mac = UiPlatform.PretendMac();
        var card = new PenSwitchCard { DataContext = Row(1) };
        var w = new Window { Content = card, Width = 400, Height = 400 }; w.Show(); Dispatcher.UIThread.RunJobs();
        Assert.True(card.FindControl<StackPanel>("DoublePressRow")!.IsEffectivelyVisible);
        Assert.Equal("Double press: Off", card.FindControl<TextBlock>("DoublePressText")!.Text);
        Assert.Equal("Double press…", card.FindControl<Button>("BtnDoublePress")!.Content);
        w.Close();
    }

    [AvaloniaFact]
    public void A_set_second_action_is_named()
    {
        using var mac = UiPlatform.PretendMac();
        var row = Row(2, second: AuxBinding.OpenApp("/Applications/Safari.app"));
        Assert.Equal("Double press: Open Safari", row.DoublePressLabel);
    }

    [AvaloniaFact]
    public void The_radial_menu_button_has_no_Double_press()
    {
        using var mac = UiPlatform.PretendMac();
        Assert.False(Row(2, own: AuxBinding.RadialMenu(null)).ShowDoublePress);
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
    public void The_double_press_editor_offers_no_Radial_menu_tab()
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
