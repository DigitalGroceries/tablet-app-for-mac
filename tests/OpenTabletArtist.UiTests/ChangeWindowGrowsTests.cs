using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Helpers;
using OpenTabletArtist.ViewModels;
using OpenTabletArtist.Views;
using Xunit;

namespace OpenTabletArtist.UiTests;

/// <summary>V35 #353 (test build 2, Digital Groceries 17 Dec 2026 15:02 UTC: "that page where only half of the keyboard is seen and I have to
/// use a slider in order to see the whole page needs fixing so I shouldnt have to use a slider in order to see the whole menu if the app
/// window size allows it. Currently no matter how big the app window size is it always stays half hidden."): the Change… / Long press…
/// window grows to show its whole Keyboard tab when the app window has room, and follows the app window when it is resized.</summary>
[Collection("InWindowSheet")]   // V36 44d: sheet tests share InWindowSheet's state and the one UI thread; run them one at a time
public class ChangeWindowGrowsTests
{
    private static void Settle(Window w) { for (int i = 0; i < 8; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); } }

    private static (Border Sheet, ScrollViewer Keys) Parts(Window mw)
    {
        var sheet = mw.GetVisualDescendants().OfType<Border>().First(b => b.Name == "Sheet");
        var keys = sheet.GetVisualDescendants().OfType<ScrollViewer>().First(v => v.IsEffectivelyVisible);
        return (sheet, keys);
    }

    [AvaloniaFact]
    public void The_Keyboard_tab_shows_whole_when_the_window_has_room_and_follows_a_resize()
    {
        var mw = new MainWindow { Width = 1100, Height = 1000 };
        mw.Show();
        InWindowSheet.MainOverride = () => mw;
        BindingEditorDialog? dialog = null;
        try
        {
            using (BindingEditorContext.KeyboardSettingsScope(() => { }))
            {
                dialog = new BindingEditorDialog(new BindingEditorViewModel(AuxBinding.Unbound, "Pen button 1"));
                _ = InWindowSheet.ShowDialogAsync(dialog, mw);
            }
            Settle(mw);
            var (sheet, keys) = Parts(mw);
            Assert.True(keys.Extent.Height <= keys.Viewport.Height + 1,
                $"Keyboard tab still hidden: extent {keys.Extent.Height}, viewport {keys.Viewport.Height}, sheet {sheet.Bounds.Height}");
            Assert.True(sheet.Bounds.Height > 580);

            mw.Height = 700; Settle(mw);            // a small window: the sheet fits inside it (and scrolls)
            (sheet, keys) = Parts(mw);
            Assert.True(sheet.Bounds.Height <= 700 - 48 + 1, $"sheet {sheet.Bounds.Height} taller than the room");

            mw.Height = 1000; Settle(mw);           // big again: whole again
            (sheet, keys) = Parts(mw);
            Assert.True(keys.Extent.Height <= keys.Viewport.Height + 1, $"after growing back: extent {keys.Extent.Height}, viewport {keys.Viewport.Height}");
        }
        finally { dialog?.Close(); Settle(mw); InWindowSheet.MainOverride = null; mw.Close(); }
    }

    [AvaloniaFact]
    public void GrowHeight_adds_what_is_hidden_within_the_room()
    {
        Assert.Equal(634, InWindowSheet.GrowHeight(580, new[] { (423.0, 369.0) }, 580, 900));
        Assert.Equal(600, InWindowSheet.GrowHeight(580, new[] { (423.0, 369.0) }, 580, 600));   // the room wins
        Assert.Equal(580, InWindowSheet.GrowHeight(580, new[] { (300.0, 369.0) }, 580, 900));   // nothing hidden: stays
        Assert.Equal(500, InWindowSheet.GrowHeight(580, Array.Empty<(double, double)>(), 580, 500));
    }
}
