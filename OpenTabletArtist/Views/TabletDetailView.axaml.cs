using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.LogicalTree;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Avalonia.Threading;
using OpenTabletArtist.Controls;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;

namespace OpenTabletArtist.Views;

/// <summary>
/// Hosts a single tablet's tabbed settings (DataContext is a <see cref="TabletDetailViewModel"/>).
/// Owns the view-side lifecycle: stream the live device reports only while a live tab (Buttons /
/// Wheels) is visible (#102), refresh the display list when monitors change (#95), and deep-link to
/// the tab that carries a health-issue fix. Scoped to the view's attach/detach.
/// </summary>
public partial class TabletDetailView : UserControl, ITabbedContent
{
    private Screens? _screens;

    // V33 #287: a key's menu starts with the chosen application's actions.
    // V33 #303: a ring mode's and the centre button's "{App} actions…" menus.
    private void OnRingModeActionsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Button { DataContext: RingModeRow row } button) RingActionMenu.OpenMode(button, row);
    }

    private void OnRingCentreActionsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Button { DataContext: WheelEditor { RingModes: { } editor } } button) RingActionMenu.OpenCentre(button, editor);
    }

    private void OnKeyMenuOpening(object? sender, EventArgs e)
    {
        if (sender is MenuFlyout menu && menu.Target?.DataContext is ButtonBinding key) KeyActionMenu.Fill(menu, key);
    }

    // V33 #286: the key's label screen: Return keeps the name (the box gives up the typing, which saves it), Escape puts the old one back.
    static TabletDetailView()
    {
        InputElement.KeyDownEvent.AddClassHandler<TextBox>((box, e) =>
        {
            if ((box.Name != "KeyNameBox" && box.Name != "RingCentreActionName") || (e.Key != Key.Enter && e.Key != Key.Return && e.Key != Key.Escape)) return;
            if (box.DataContext is ButtonBinding key)
            {
                if (e.Key == Key.Escape) box.Text = key.NameText;
                else key.NameText = box.Text ?? "";
            }
            else if (box.DataContext is WheelEditor { RingModes: { } ring })   // V33 #303, rest: the centre button's name
            {
                if (e.Key == Key.Escape) box.Text = ring.CentreNameText;
                else ring.CentreNameText = box.Text ?? "";
            }
            TopLevel.GetTopLevel(box)?.Focus();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    public TabletDetailView()
    {
        InitializeComponent();
        // Digital Groceries 22 Dec 2026 ("I can enter the value but cant move the slider"): while the Size handle is held, the area read back
        // from the tablet must not move it (TabletDetailViewModel.ActiveAreaSizeDragging).
        // V36 item 38 (Digital Groceries' Mapping mockup): Rotation and the patch column end where the tablet drawing ends, not at the box edge.
        ActiveAreaDiagramControl.LayoutUpdated += (_, _) => AlignToDrawing();
        // V36 item 44a (Grok Bot's review, 22 Dec 2026): a click or drag on the slider's TRACK raises no Thumb drag events, so the size still
        // snapped back there. Held = the left button is down anywhere on the slider (seen before the slider handles it: tunnel, handled too).
        void Held(bool held) { if (DataContext is ViewModels.TabletDetailViewModel vm) vm.ActiveAreaSizeDragging = held; }
        MapSizeSlider.AddHandler(PointerPressedEvent, (_, e) => { if (e.GetCurrentPoint(MapSizeSlider).Properties.IsLeftButtonPressed) Held(true); },
            Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        MapSizeSlider.AddHandler(PointerReleasedEvent, (_, _) => Held(false), Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        MapSizeSlider.AddHandler(PointerCaptureLostEvent, (_, _) => Held(false), handledEventsToo: true);
        MapSizeSlider.AddHandler(Avalonia.Controls.Primitives.Thumb.DragStartedEvent, (_, _) => Held(true));
        MapSizeSlider.AddHandler(Avalonia.Controls.Primitives.Thumb.DragCompletedEvent, (_, _) => Held(false));
        // Build L: arrow keys scroll the visible tab (Page Up/Down, Home/End are handled by ScrollViewer itself).
        // Not while a control that uses the arrows has focus (text box, slider, dropdown, list).
        AddHandler(KeyDownEvent, OnTabKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
        AddHandler(KeyUpEvent, OnTabKeyUp, RoutingStrategies.Bubble, handledEventsToo: true);   // V36 item 48 M2: end of a held run
        // Build O: the Tool tile follows the open tab (and picks the tab group), from load on.
        foreach (var t in new[] { ButtonsTab, WheelsTab, PenTab, KeyboardTab, TiltTab, TouchTab, MappingTab, AboutTab, CalibrationTab, FiltersTab, JsonTab, HoverTab })
            t.IsCheckedChanged += (_, _) => SyncToolChips();
        PenTab.IsCheckedChanged += OnLiveTabChanged;
        SyncToolChips();
        ApplyLanguage();
        HookRadialSliders();
        HookTypedTiltBoxes();
        HookAppDrag();   // V33 #296
        // Digital Groceries 18 Dec: the inside of the Eraser and Tip circles does the same as Eraser Feel and Tip Feel. No new drawing.
        AppRowAddItem.Header = AppProfileTile.AddMenuLabel;   // V33 #298
        // Digital Groceries 9 Nov: About ExpressKeys beside the key list when there is room, under it when there is not.
        ExpressKeysPage.SizeChanged += (_, e) => LayoutExpressKeysPage(e.NewSize.Width);
        // V33: beside the keys, About starts level with the top of the keys' frame.
        ExpressKeysList.LayoutUpdated += (_, _) => AlignAboutWithKeysFrame();
        // Touch ring: About sits over the top right of the page; keep the ring table below it, however many
        // lines the About text wraps to in the chosen language.
        WheelsPage.LayoutUpdated += (_, _) => KeepRingTableClearOfAbout();
        // Build 17 (Digital Groceries' pager task list 1, items 6 and 9): the Pen page's heading and right column follow the drawing and cards.
        PenPageOuter.LayoutUpdated += (_, _) => LayoutPenPage();
        Localizer.LanguageChanged += ApplyLanguage;
        DetachedFromLogicalTree += (_, _) => Localizer.LanguageChanged -= ApplyLanguage;
    }

    // Digital Groceries 18 Dec 2026: clicking the inside of the Eraser circle does what the Eraser Feel button does, and the Tip circle does what Tip Feel does. The drawing stays as it is.
    private void OnEraserCirclePressed(object? sender, PointerPressedEventArgs e) => SelectPenEndFromCircle(eraser: true, e);

    private void OnTipCirclePressed(object? sender, PointerPressedEventArgs e) => SelectPenEndFromCircle(eraser: false, e);

    /// <summary>V36 item 18 (Digital Groceries 21 Dec 2026: "The keyboard should be clickable opening the floating keyboard when clicked."): a click on
    /// the keyboard picture opens the real floating keyboard under the pointer, the same window pen button 1 and the radial menu open.
    /// V36 item 73 (Digital Groceries 25 Dec 2026: "The floating keyboard , colour palette and radial menu canbe closed only by their own X buttons or a
    /// pen button or a tablet expresskey that is set to close them."): the picture only opens it; a click while it is open does nothing.</summary>
    private void OnKeyboardPicturePressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || sender is not Visual v) return;
        var at = v.PointToScreen(e.GetPosition(v));
        if (!Services.FloatingKeyboard.Instance.IsShown) Services.FloatingKeyboard.Instance.Show(at.X, at.Y);
        e.Handled = true;
    }

    private void SelectPenEndFromCircle(bool eraser, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        ShowPenEndFromCircle(eraser);
        e.Handled = true;
    }

    /// <summary>Digital Groceries 18 Dec 2026: the inside of the circle does the same as the Eraser Feel or Tip Feel button. The drawing does not change.</summary>
    internal void ShowPenEndFromCircle(bool eraser)
    {
        if (DataContext is not ViewModels.TabletDetailViewModel vm) return;
        if (eraser) vm.EraserSettingsShown = true;
        else vm.TipSettingsShown = true;
    }

    /// <summary>V33 (Digital Groceries 2 Dec 2026: "Make the default frame width size as big as the ExpressKeys menu frame width", and "Not
    /// under because if tablet has 12 keys you wouldnt even see it"): About ExpressKeys sits beside the key list, 600 wide like it when the
    /// page has room, narrower when it hasn't (never under 300). Only a page too narrow even for that puts it under the list.</summary>
    internal const double ExpressKeysListWidth = 600, ExpressKeysGutter = 40, AboutExpressKeysMinWidth = 300;
    internal const double ExpressKeysSideBySideWidth = ExpressKeysListWidth + ExpressKeysGutter + AboutExpressKeysMinWidth;

    internal void LayoutExpressKeysPage(double width)
    {
        var beside = width >= ExpressKeysSideBySideWidth;
        Grid.SetRow(AboutExpressKeys, beside ? 0 : 1);
        Grid.SetColumn(AboutExpressKeys, beside ? 1 : 0);
        Grid.SetColumnSpan(AboutExpressKeys, beside ? 1 : 2);
        AboutExpressKeys.MaxWidth = double.PositiveInfinity;
        AboutExpressKeys.Width = beside ? Math.Min(ExpressKeysListWidth, width - ExpressKeysListWidth - ExpressKeysGutter) : ExpressKeysListWidth;
    }

    void AlignAboutWithKeysFrame()
    {
        var beside = Grid.GetRow(AboutExpressKeys) == 0;
        var top = beside && ExpressKeysBox.IsVisible && ExpressKeysBox.TranslatePoint(new Point(0, 0), ExpressKeysList) is { } at ? at.Y : 0;
        if (Math.Abs(AboutExpressKeys.Margin.Top - top) > 0.5) AboutExpressKeys.Margin = new Thickness(0, top, 0, 0);
    }

    /// <summary>Digital Groceries 9 Nov: the Touch ring table (Toggle | Function | Speed) spans the full page width, under the
    /// About block in the top right. Push it down when About is taller than the controls beside it.</summary>
    void KeepRingTableClearOfAbout()
    {
        if (!WheelsPage.IsEffectivelyVisible || !AboutTouchRing.IsVisible) return;
        var aboutBottom = AboutTouchRing.Bounds.Bottom;
        foreach (var d in WheelsPage.GetVisualDescendants().OfType<Grid>())
        {
            if (d.Name != "RingDiagram" || !d.IsEffectivelyVisible) continue;
            if (d.TranslatePoint(new Point(0, 0), WheelsPage) is not { } at) continue;
            var naturalTop = at.Y - d.Margin.Top + RingDiagramTopMargin;
            var top = RingDiagramTopMargin + Math.Max(0, aboutBottom + 12 - naturalTop);
            if (Math.Abs(d.Margin.Top - top) > 0.5) d.Margin = new Thickness(d.Margin.Left, top, d.Margin.Right, d.Margin.Bottom);
        }
    }

    const double RingDiagramTopMargin = 8;

    /// <summary>The heading's smallest and largest font size (20 was its size before build 17).</summary>
    internal const double PenHeadingMinSize = 20, PenHeadingMaxSize = 36;
    /// <summary>The least gap between the button cards and the right column (radial menu and palette).</summary>
    internal const double PenRightColumnMinGap = 12;

    /// <summary>
    /// Build 17 (Digital Groceries' pager task list 1, 21 Nov ~21:07):
    /// item 6, "PRESS A BUTTON TO TEST IT" "need to be bigger so it stretches from the pen to the right [edge] of the buttons just
    /// like in the mockup": the heading starts at the pen's barrel and ends at the right edge of the button cards, in the font
    /// size that makes the idle heading fill that width on one line (never below its old 20); the other texts it shows use the
    /// same size and wrap inside the same width;
    /// item 9, "The radial menu and the palette menu needs to be position exactly in the verticle centre of their fields": the
    /// right column is centred between the right edge of the button cards and the page's right edge (his mockup's guide lines).
    /// </summary>
    internal void LayoutPenPage()
    {
        if (!PenPageOuter.IsEffectivelyVisible) return;
        if (PenDrawing.TranslatePoint(new Point(PenDiagram.BarrelLeft, 0), PenMiddle) is { } barrel
            && PenCardsColumn.TranslatePoint(new Point(PenCardsColumn.Bounds.Width, 0), PenMiddle) is { } cardsEnd)
        {
            double left = Math.Round(barrel.X), width = Math.Max(0, Math.Round(cardsEnd.X - left));
            if (Math.Abs(PenButtonTestRow.Margin.Left - left) > 0.5) PenButtonTestRow.Margin = new Thickness(left, 0, 0, 12);
            if (double.IsNaN(PenButtonTestRow.Width) || Math.Abs(PenButtonTestRow.Width - width) > 0.5) PenButtonTestRow.Width = width;
            var size = PenHeadingSize(width);
            // the line and its unseen sizer copies (which keep the row as tall as the tallest text) share the size
            foreach (var t in PenButtonTestSizer.GetVisualDescendants().OfType<TextBlock>().Append(PenButtonTestLine))
                if (Math.Abs(t.FontSize - size) > 0.1) t.FontSize = size;
        }
        if (PenCardsColumn.TranslatePoint(new Point(PenCardsColumn.Bounds.Width, 0), PenPageOuter) is { } cards)
        {
            var pane = PenPageOuter.FindAncestorOfType<Border>();
            double fieldLeft = cards.X, fieldRight = PenPageOuter.Bounds.Width + (pane?.Padding.Right ?? 0);
            double colLeft = PenPageOuter.ColumnDefinitions[0].ActualWidth + PenPageOuter.ColumnDefinitions[1].ActualWidth;
            double w = PenRightColumn.Bounds.Width;
            if (w <= 0) return;
            // V36 item 1 (Digital Groceries 19 Dec 2026: "Can you anker the radial menu and the colour palette to the pen menu so it doesnt
            // float away when the window is resized?"): the column keeps the small gap it has in the smallest window, right beside the
            // button cards, at every width (it was centred in the space to the right, so it drifted off in a wide window).
            double margin = Math.Round(fieldLeft + PenRightColumnMinGap - colLeft, 1);
            if (Math.Abs(PenRightColumn.Margin.Left - margin) > 0.25)
                PenRightColumn.Margin = new Thickness(margin, 0, Math.Min(0, -(pane?.Padding.Right ?? 0)), 0);
        }
    }

    /// <summary>The font size at which the idle heading ("PRESS A BUTTON TO TEST IT" in the chosen language) is
    /// <paramref name="width"/> wide, between <see cref="PenHeadingMinSize"/> and <see cref="PenHeadingMaxSize"/>.</summary>
    internal double PenHeadingSize(double width)
    {
        var idle = Vm?.PenButtonTestAllTexts.FirstOrDefault();
        if (string.IsNullOrEmpty(idle) || width <= 0) return PenHeadingMinSize;
        // V35 #342c-4 (the owner, 17 Dec 2026: "move «IT» up next to the upper line"): the heading is two lines. The size is
        // the old one (the whole text on one line, never below 20), unless the longer of the two lines is wider than the row
        // at that size: then just small enough for it to fit, so "IT" never drops to the second line.
        var culture = System.Globalization.CultureInfo.CurrentUICulture;
        var face = new Typeface(PenButtonTestLine.FontFamily, PenButtonTestLine.FontStyle, FontWeight.Black);
        // measured only, never drawn, so no brush (the app has no pure white anywhere: BuildR2LightnessTests)
        double At20(string t) => new FormattedText(t, culture, FlowDirection.LeftToRight, face, 20, null).WidthIncludingTrailingWhitespace;
        var lines = idle.ToUpper(culture).Split('\n');
        var at20 = At20(string.Join(" ", lines));
        if (at20 <= 0) return PenHeadingMinSize;
        // the largest size (in 0.05 steps) at which the line still fits: the helper's check found the 1% margin left it 2-4 px
        // short of the cards' edge (Digital Groceries: "stretches from the pen to the right [edge] of the buttons")
        var size = Math.Clamp(Math.Floor(20 * width / at20 * 20) / 20, PenHeadingMinSize, PenHeadingMaxSize);
        if (lines.Length > 1)
        {
            var widest = lines.Max(At20);
            if (widest > 0) size = Math.Min(size, Math.Floor(20 * (width - 1) / widest * 20) / 20);
        }
        return size;
    }

    /// <summary>Version 8: refresh high-visibility Tablet chrome when the language preference changes.</summary>
    void ApplyLanguage()
    {
        Localizer.EnsureLoaded();
        if (LblDevice != null) LblDevice.Text = Localizer.T("tablet.device");
        if (LblTool != null) LblTool.Text = Localizer.T("tablet.tool");
        if (LblApplication != null) LblApplication.Text = Localizer.T("tablet.application");
        if (LblFunctions != null) LblFunctions.Text = Localizer.T("tablet.tool.functions");
        if (LblToolPen != null) LblToolPen.Text = Localizer.T("tablet.tool.pen");
        if (LblMore != null) LblMore.Text = Localizer.T("tablet.tool.more");
        if (LblAll != null) LblAll.Text = Vm?.AllAppLabel ?? Localizer.T("tablet.app.all");
        if (ToolFunctionsButton != null) ToolTip.SetTip(ToolFunctionsButton, Localizer.T("tablet.tool.functions"));
        if (ToolPenButton != null) ToolTip.SetTip(ToolPenButton, Localizer.T("tablet.tool.pen"));
        if (ToolMoreButton != null) ToolTip.SetTip(ToolMoreButton, Localizer.T("tablet.tool.more"));
        if (AppAllTile != null) ToolTip.SetTip(AppAllTile, Vm?.AllAppLabel ?? Localizer.T("tablet.app.all"));
        if (BtnReport != null) BtnReport.Content = ReportViewModel.MenuLabel;

        if (ButtonsTab != null) ButtonsTab.Content = Localizer.T("tablet.tab.expresskeys");
        // V33 #273: WheelsTab is bound to WheelsTabLabel (Touch Ring / Dial / Touch Strip), which follows the language itself.
        if (PenTab != null) PenTab.Content = Localizer.T("tablet.tab.pen");
        if (MappingTab != null) MappingTab.Content = Localizer.T("tablet.tab.mapping");
        if (KeyboardTab != null) KeyboardTab.Content = Localizer.Te("tablet.tab.keyboard", "keyboard");
        if (TouchTab != null) TouchTab.Content = Localizer.Te("tablet.tab.touch", "touch");   // V36 item 22
        if (TiltTab != null) TiltTab.Content = Localizer.Te("tablet.tab.tilt", "tilt & rotation");   // V36 item 24
        if (AboutTab != null) AboutTab.Content = Localizer.T("tablet.tab.about");
        if (CalibrationTab != null) CalibrationTab.Content = Localizer.T("tablet.tab.calibration");
        if (HoverTab != null) HoverTab.Content = Localizer.T("tablet.tab.hover");
        if (FiltersTab != null) FiltersTab.Content = Localizer.T("tablet.tab.filters");
        if (JsonTab != null) JsonTab.Content = Localizer.T("tablet.tab.json");

        if (PenTiltLabel != null) PenTiltLabel.Text = Localizer.T("tablet.pen.tilt");
        if (PenTiltSwitch != null) Avalonia.Automation.AutomationProperties.SetName(PenTiltSwitch, Localizer.T("tablet.pen.tilt"));
        if (PenSoft != null) PenSoft.Text = Localizer.T("tablet.pen.soft");
        if (PenFirm != null) PenFirm.Text = Localizer.T("tablet.pen.firm");
        if (PenDoubleClickDistanceGroup != null) PenDoubleClickDistanceGroup.Header = Localizer.Te("tablet.pen.double_click_distance", "Double Click Fix");
        if (PenDoubleClickDefault != null) PenDoubleClickDefault.Text = Localizer.Te("tablet.pen.double_click_default", "Default");
        if (PenDoubleClickDefaultButton != null)
            Avalonia.Automation.AutomationProperties.SetName(PenDoubleClickDefaultButton,
                Localizer.Te("tablet.pen.double_click_default", "Default"));
        if (PenDoubleClickOff != null) PenDoubleClickOff.Text = Localizer.Te("tablet.pen.double_click_off", "Off");
        if (PenDoubleClickLarge != null) PenDoubleClickLarge.Text = Localizer.Te("tablet.pen.double_click_large", "Large");
        if (PenDoubleClickNote != null) PenDoubleClickNote.Text = Localizer.Te("tablet.pen.double_click_note", "How far the pen tip may wobble during a click before it counts as a drag. Off for drawing apps that need every movement.");
        if (PenCustomise != null) PenCustomise.Content = Localizer.T("tablet.pen.customise");
        // V29 #180 (Digital Groceries' mockup): one name for both ends' manual pressure.
        if (ManualTipPressureFrame != null) ManualTipPressureFrame.Header = Localizer.Te("tablet.pen.manual_pressure", "Manual Pressure");
        if (ManualEraserPressureFrame != null) ManualEraserPressureFrame.Header = Localizer.Te("tablet.pen.manual_pressure", "Manual Pressure");
        if (EraserChangeButton != null) EraserChangeButton.Content = Localizer.T("tablet.pen.change");
        if (PenManualNote != null) PenManualNote.Text = Localizer.T("tablet.pen.manual_tip_note");

        if (EraserSoft != null) EraserSoft.Text = Localizer.T("tablet.pen.soft");
        if (EraserFirm != null) EraserFirm.Text = Localizer.T("tablet.pen.firm");
        if (EraserCustomizeButton != null) EraserCustomizeButton.Content = Localizer.T("tablet.pen.customise");

        if (LblMapSize != null) LblMapSize.Text = Localizer.T("tablet.mapping.size");
        if (LblMapRotation != null) LblMapRotation.Text = Localizer.T("tablet.mapping.rotation");
        // V36 item 38 (Digital Groceries' Mapping mockup, 22 Dec 2026): "Tablet area", the patch column's words.
        if (LblMapTablet != null) LblMapTablet.Text = Localizer.Te("tablet.mapping.tablet_area", "Tablet area");
        if (LblChosenPatch != null) LblChosenPatch.Text = Localizer.Te("tablet.mapping.chosen_patch", "Chosen patch\n(screen pixels)");
        if (RemovePatchButton != null) RemovePatchButton.Content = Localizer.Te("tablet.mapping.remove_patch", "Remove patch");
        if (LblPatchWidth != null) LblPatchWidth.Text = Localizer.Te("tablet.mapping.patch_width", "Width");
        if (LblPatchHeight != null) LblPatchHeight.Text = Localizer.Te("tablet.mapping.patch_height", "Height");
        if (LblMapActiveArea != null) LblMapActiveArea.Text = Localizer.T("tablet.mapping.active_area");
        if (LblMapArea != null) LblMapArea.Text = Localizer.T("tablet.mapping.area");
        if (LblMapDimensions != null) LblMapDimensions.Text = Localizer.T("tablet.mapping.dimensions");
        if (LblMapDiagonal != null) LblMapDiagonal.Text = Localizer.T("tablet.mapping.diagonal");
        if (LblMapAspect != null) LblMapAspect.Text = Localizer.T("tablet.mapping.aspect");
        if (BtnDisplaySettings != null) BtnDisplaySettings.Content = Localizer.T("tablet.mapping.display_settings");

        // TASKS #28/#29: "Touch ring" / "All touch rings" (follows the tablet; bound to the view model) and the
        // Off / On words either side of both switches.
        if (LblWheelsOff != null) LblWheelsOff.Text = Localizer.Te("tablet.switch.off", "Off");
        if (LblWheelsOn != null) LblWheelsOn.Text = Localizer.Te("tablet.switch.on", "On");
        if (LblButtonsOff != null) LblButtonsOff.Text = Localizer.Te("tablet.switch.off", "Off");
        if (LblButtonsOn != null) LblButtonsOn.Text = Localizer.Te("tablet.switch.on", "On");
        // LblAboutTouchRing, LblRingAboutTurns and LblRingAboutDial are bound to the view model (V33: they name the tablet's part).
        if (LblAboutExpressKeys != null) LblAboutExpressKeys.Text = Localizer.T("tablet.expresskeys.about");
        if (LblPerAppBindingsNote != null) LblPerAppBindingsNote.Text = Localizer.T("tablet.app.bindings_only_note");
        if (BtnOptions != null) BtnOptions.Content = Localizer.T("tablet.options");

        if (LblModel != null) LblModel.Text = Localizer.T("tablet.about.model");
        if (LblFeatures != null) LblFeatures.Text = Localizer.T("tablet.about.features");
        if (LblTouchTrackpad != null) LblTouchTrackpad.Text = Localizer.Te("tablet.about.touch_trackpad_switch", "Touch trackpad (BETA)");

        if (LblScreenArea != null) LblScreenArea.Text = Localizer.T("tablet.mapping.screen_area").TrimEnd(':', ' ', '：').ToUpper(System.Globalization.CultureInfo.CurrentUICulture);
        if (BtnDisplaySettings != null) BtnDisplaySettings.Content = Localizer.Te("tablet.mapping.display_settings", "Display Settings");
        if (LblAllDisplays != null) LblAllDisplays.Text = Localizer.T("tablet.mapping.all_displays");
        if (LblOneDisplay != null) LblOneDisplay.Text = Localizer.T("tablet.mapping.one_display");
        if (ChkForceProportions != null) ChkForceProportions.Content = Localizer.T("tablet.mapping.force_proportions");
        if (LblScreenMasks != null) LblScreenMasks.Text = Localizer.Te("tablet.mapping.patch_help",
            "Right-click the mapped screen to block a patch.\nDrag a patch box to move it, or a corner to resize it.\nRight-click a patch box to remove it.\nThe pen will stay outside your patch boxes (example: avoiding Hot Corners action triggering)");

        if (LblEnableButtons != null) LblEnableButtons.Text = Localizer.Te("tablet.expresskeys.enable", "All buttons");
        if (LblExpressKeysBody != null) LblExpressKeysBody.Text = Localizer.T("tablet.expresskeys.body");
        if (LblExpressKeysPress != null) LblExpressKeysPress.Text = Localizer.T("tablet.expresskeys.press_hint");
        if (LblExpressKeysLabel != null) LblExpressKeysLabel.Text = Localizer.Te("tablet.expresskeys.label_hint", "Type a name in the green box to remember what the button does.");
        if (LblExpressKeysEnableNote != null) LblExpressKeysEnableNote.Text = Localizer.T("tablet.expresskeys.enable_note");
        if (LblExpressKeysChoose != null) LblExpressKeysChoose.Text = Localizer.Te("tablet.expresskeys.choose_hint",
            "Click a button's number or name to choose what it does.");
        if (LblExpressKeysPerApp != null) LblExpressKeysPerApp.Text = Localizer.Te("tablet.expresskeys.per_app",
            "Each application can have its own settings: pick it in the Application row above.");
        if (LblExpressKeysKeyNote != null) LblExpressKeysKeyNote.Text = Localizer.Te("tablet.expresskeys.key_note",
            "To turn off just one button, click its number or name and choose Turn off.");
        // LblRingAboutEnable is bound to the view model's WheelAboutEnableText (one ring or several).
        if (KeysDefaultButton != null) KeysDefaultButton.Content = Localizer.T("tablet.pen.default");
        if (SetUpButtonsButton != null)
        {
            SetUpButtonsButton.Content = Localizer.Te("keymap.title", "Set up my buttons");
            ToolTip.SetTip(SetUpButtonsButton, Localizer.Te("keymap.page_tip",
                "Show the app where each key sits on your tablet, one key at a time. The keys are then listed in that order."));
        }

        if (LblPenCurrentPressure != null) LblPenCurrentPressure.Text = Localizer.T("tablet.pen.current_pressure");
        if (LblPenClick != null) LblPenClick.Text = Localizer.T("tablet.pen.click");
        if (LblPenFull != null) LblPenFull.Text = Localizer.T("tablet.pen.full");

        if (LblEraserCurrentPressure != null) LblEraserCurrentPressure.Text = Localizer.T("tablet.pen.current_pressure");
        if (LblEraserClick != null) LblEraserClick.Text = Localizer.T("tablet.pen.click");
        if (LblEraserFull != null) LblEraserFull.Text = Localizer.T("tablet.pen.full");
        if (LblEraserManualNote != null) LblEraserManualNote.Text = Localizer.T("tablet.eraser.manual_note");

        if (AppAddButton != null) ToolTip.SetTip(AppAddButton, Localizer.T("tablet.app.add_tip"));
        if (DeviceAddButton != null) ToolTip.SetTip(DeviceAddButton, Localizer.Te("tablet.device.add_tip", "Add a tablet."));
        if (DeviceRemoveButton != null) ToolTip.SetTip(DeviceRemoveButton, Localizer.Te("tablet.device.remove_tip", "Forget this tablet and its settings."));
        if (ToolAddButton != null) ToolTip.SetTip(ToolAddButton, Localizer.Te("tablet.pen.add_tip", "Add a pen."));
        if (ToolRemoveButton != null) ToolTip.SetTip(ToolRemoveButton, Localizer.Te("tablet.pen.remove_tip", "Remove the selected pen's settings."));
        if (AppRemoveButton != null) ToolTip.SetTip(AppRemoveButton, Localizer.T("tablet.app.remove_tip"));


        Vm?.RefreshLocalizedLabels();
    }

    internal void SyncToolChips()
    {
        if (ButtonsTab.IsChecked == true || WheelsTab.IsChecked == true) SelectTool(ToolFunctionsButton);
        else if (PenTab.IsChecked == true || KeyboardTab.IsChecked == true || TiltTab.IsChecked == true || TouchTab.IsChecked == true || MappingTab.IsChecked == true)
        {
            // Version 14: an extra pen tile stays selected while you move between Pen, Keyboard and Mapping.
            if (string.IsNullOrEmpty(Vm?.SelectedPenKey)) SelectTool(ToolPenButton);
        }
        else if (AboutTab.IsChecked == true || CalibrationTab.IsChecked == true || FiltersTab.IsChecked == true
                 || JsonTab.IsChecked == true || HoverTab.IsChecked == true) SelectTool(ToolMoreButton);
    }

    // Build R2: the Tool tiles are exclusive by hand. Their GroupName stopped grouping them once the panel moved
    // out of the header (R), so Functions and Pen could both stay lit and both tab groups showed.
    private void SelectTool(RadioButton tile)
    {
        foreach (var t in new[] { ToolFunctionsButton, ToolPenButton, ToolMoreButton })
            t.IsChecked = ReferenceEquals(t, tile);
        // Version 14: a base tile clears any extra-pen selection; the Pen tabs follow the Pen tool.
        if (Vm != null)
        {
            Vm.SelectedPenKey = null;
            Vm.PenToolActive = ReferenceEquals(tile, ToolPenButton);
        }
    }

    /// <summary>Version 14: an extra pen tile — the Pen tabs, editing that pen's own settings.</summary>
    private void OnPenProfileTile(object? s, RoutedEventArgs e)
    {
        if (s is not Control { Tag: string key } || Vm is null) return;
        foreach (var t in new[] { ToolFunctionsButton, ToolPenButton, ToolMoreButton }) t.IsChecked = false;
        Vm.PenToolActive = true;
        if (PenTab.IsChecked != true && KeyboardTab.IsChecked != true && TiltTab.IsChecked != true && TouchTab.IsChecked != true && MappingTab.IsChecked != true) PenTab.IsChecked = true;
        Vm.SelectPenProfileCommand.Execute(key);
    }

    private async void OnDeviceAdd(object? s, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.AddTabletAsync();
    }

    private async void OnDeviceRemove(object? s, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.ForgetCommand.ExecuteAsync(null);
    }

    private async void OnToolAdd(object? s, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.AddPenAsync();
    }

    private async void OnToolRemove(object? s, RoutedEventArgs e)
    {
        if (Vm is null) return;
        await Vm.RemoveSelectedPenCommand.ExecuteAsync(null);
        if (string.IsNullOrEmpty(Vm.SelectedPenKey)) SelectTool(ToolPenButton);
    }

    private void OnPenSeen(string tablet, Domain.PenToolSignal pen) => Vm?.OnPenSeen(tablet, pen);

    // Build O: Tool tiles choose the tab group, like Wacom's Tool row.
    private void OnToolFunctions(object? s, RoutedEventArgs e) { ButtonsTab.IsChecked = true; SelectTool(ToolFunctionsButton); }
    private void OnToolPen(object? s, RoutedEventArgs e) { PenTab.IsChecked = true; SelectTool(ToolPenButton); }

    /// <summary>V29 #177: the Pen page's "Keyboard settings…" link (under pen button 1) opens the Keyboard tab.</summary>
    /// <summary>V35 #342b: "Keyboard settings…" in Change… / Long press… shows this page's Keyboard tab.</summary>
    private void OnKeyboardSettingsRequested() => Avalonia.Threading.Dispatcher.UIThread.Post(() => KeyboardTab.IsChecked = true);
    private void OnToolMore(object? s, RoutedEventArgs e) { AboutTab.IsChecked = true; SelectTool(ToolMoreButton); }

    private void OnTileScrollLeft(object? s, RoutedEventArgs e) => ScrollTiles(s, -60);
    private void OnTileScrollRight(object? s, RoutedEventArgs e) => ScrollTiles(s, 60);
    private void ScrollTiles(object? s, double dx)
    {
        if ((s as Control)?.Tag is string name && this.FindControl<ScrollViewer>(name) is { } sv)
            sv.Offset = new Vector(Math.Max(0, sv.Offset.X + dx), sv.Offset.Y);
    }

    /// <summary>TASKS #63 / v27: the transparency and size number boxes under the radial picture: Enter or leaving the box
    /// applies the typed value (transparency: "40", "40%", "40,5", clamped to 0-100; size: clamped to 1-50; text that is not
    /// a number, or an empty box, puts the old value back). Up / Down change it by 1.</summary>
    private void HookRadialSliders()
    {
        HookRadialCentreHints();
        HookRadialNumberBox("RadialTransparencyBox",
            pv => pv.TransparencyInput,
            (pv, text) => pv.TransparencyInput = text,
            pv => pv.Transparency,
            "transparency");
        HookRadialNumberBox("RadialSizeBox",
            pv => pv.SizeInput,
            (pv, text) => pv.SizeInput = text,
            pv => pv.SizeStep,
            "size");
    }

    /// <summary>v27 (Digital Groceries 21:56): a click on one of the four inner icons (X, pencil, circular arrow, hand) explains
    /// what that button does in the real menu, under the picture, and does not open the editor or change a slice.</summary>
    private void HookRadialCentreHints()
    {
        var pie = this.FindControl<RadialMenuPie>("RadialSpotPie");
        if (pie == null)
        {
            AppLog.Warn("Radial menu settings: the picture or its inner icons could not be hooked.");
            return;
        }
        pie.CentreClicked += code => Vm?.RadialPreview?.ExplainCentre(code);
    }

    private void HookRadialNumberBox(string name,
        Func<ViewModels.RadialMenuEditorViewModel, string> get,
        Action<ViewModels.RadialMenuEditorViewModel, string> set,
        Func<ViewModels.RadialMenuEditorViewModel, int> value,
        string kind)
    {
        var box = this.FindControl<TextBox>(name);
        if (box == null) { AppLog.Warn($"Radial menu settings: the {kind} box is missing from the Pen page."); return; }
        box.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            var pv = Vm?.RadialPreview;
            if (pv == null) return;
            if (e.Key is Key.Enter or Key.Return) { set(pv, box.Text ?? ""); box.Text = get(pv); box.SelectAll(); e.Handled = true; }
            else if (e.Key == Key.Up) { set(pv, (value(pv) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)); e.Handled = true; }
            else if (e.Key == Key.Down) { set(pv, (value(pv) - 1).ToString(System.Globalization.CultureInfo.InvariantCulture)); e.Handled = true; }
        }, RoutingStrategies.Tunnel);
        // After leaving the box, show the real value (clamped, or the old one when the text was not a number).
        box.LostFocus += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (Vm?.RadialPreview is { } pv) box.Text = get(pv); });
    }

    /// <summary>TASKS #63: the radial picture on the Pen page was clicked: the radial menu editor for the selected table.</summary>
    /// <summary>V30 build 4: the radial menu's and colour palette's switches ask which pen button to use in a small dialog.</summary>
    private TabletDetailViewModel? _keyboardSettingsVm;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        // V35 #342b: "Keyboard settings…" in Change… / Long press… opens this page's Keyboard tab.
        if (_keyboardSettingsVm != null) _keyboardSettingsVm.KeyboardSettingsRequested -= OnKeyboardSettingsRequested;
        _keyboardSettingsVm = Vm;
        if (_keyboardSettingsVm != null) _keyboardSettingsVm.KeyboardSettingsRequested += OnKeyboardSettingsRequested;
        if (Vm is { } vm)
            vm.ChooseMenuButton = (title, body, choices) => TopLevel.GetTopLevel(this) is Window owner
                ? MenuButtonChoiceDialog.ShowAsync(owner, title, body, choices)
                : Task.FromResult<int?>(null);
    }

    private async void OnPaletteSpotClick(object? s, RoutedEventArgs e)
    {
        try
        {
            var vm = Vm;
            if (vm == null) { AppLog.Warn("Colour palette settings: the page has no view model, so the window wasn't opened."); return; }
            if (TopLevel.GetTopLevel(this) is not Window owner) { AppLog.Warn("Colour palette settings: no window to open it in."); return; }
            await vm.EditPaletteAsync(json => PaletteEditorDialog.ShowAsync(owner, json,
                w => OpenTabletArtist.Controls.MenuOnOffRow.AddTo(w, vm.PaletteSwitchLabel, vm.PaletteSwitchOn, on => vm.PaletteSwitchOn = on)));
        }
        catch (Exception ex) { AppLog.Warn("Colour palette settings: opening the palette window failed.", ex); }
    }

    // ── V36 item 57: the new Pen page (the owner's mockup of 24 Dec 2026, pen-page-v15 / eraser-menu-v6) ──────────────────────
    private void OnPenV2Clear(object? s, RoutedEventArgs e) => this.FindControl<OpenTabletArtist.Controls.PressurePreviewPair>("PenV2Preview")?.Clear();
    private void OnPenV2Copy(object? s, RoutedEventArgs e) => this.FindControl<OpenTabletArtist.Controls.PressurePreviewPair>("PenV2Preview")?.Copy();

    /// <summary>Clicking the Eraser opens the ExpressKeys menu for it (the owner: "the same preset options as the ExpressKeys including On or Of").</summary>
    /// <remarks>V36 item 70 (the owner 24 Dec 2026: "Now I have to click 2 times on a circle in order to register. Mouse or a pen the same."
    /// "Turn it back the way it was."): the circles and the press boxes act on the PRESS, as the circles did before the new page
    /// (OnEraserCirclePressed). The new page had waited for a finished "tap", which a quick second click is not (it counts as a double
    /// click), and the Eraser's open menu swallowed the next click anywhere.</remarks>
    private void OnPenV2EraserPressed(object? s, PointerPressedEventArgs e)
    {
        if (Vm is not { } vm || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        vm.EraserSettingsShown = true;   // V36 item 67a: the circle does what Eraser Feel does, and lights up ...
        if (vm.PenEraserRow is { } row && s is Control c) PenActionMenu.OpenAt(c, row, PenPress.Main, clicksPassThrough: true);   // ... plus the presets
        e.Handled = true;
    }

    /// <summary>V36 item 67a (the owner's test 24 Dec 2026: "the click in the circle duplicates what the Eraser feel and Tip feel buttons do +
    /// the preset options the ExpressKeys have"): the Tip circle shows the tip's settings and lights up. V36 item 69 (the owner 24 Dec 2026:
    /// "This menu should not exist as the pen tip should do only 1 thing always. Its a pen after all so it need to pen... Clicking the circle
    /// should highlight it and switch to Tip Feel button menu."): it opens NO menu (67a had given it the Eraser's).</summary>
    private void OnPenV2TipPressed(object? s, PointerPressedEventArgs e) => SelectPenEndFromCircle(eraser: false, e);

    private void OnPenV2SinglePress(object? s, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (Vm?.SelectedPenRow is { } row && s is Control c) PenActionMenu.OpenAt(c, row, PenPress.Main);
        e.Handled = true;
    }

    private void OnPenV2DoublePress(object? s, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (Vm?.SelectedPenRow is { } row && s is Control c) PenActionMenu.OpenAt(c, row, PenPress.Double);
        e.Handled = true;
    }

    private void OnPenV2TriplePress(object? s, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (Vm?.SelectedPenRow is { } row && s is Control c) PenActionMenu.OpenAt(c, row, PenPress.Triple);
        e.Handled = true;
    }

    private void OnPenV2LongPress(object? s, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (Vm?.SelectedPenRow is { } row && s is Control c) PenActionMenu.OpenAt(c, row, PenPress.Long);
        e.Handled = true;
    }

    private void OnPenV2WheelClick(object? s, RoutedEventArgs e)
    {
        if (Vm?.PenWheelShowsRadial == true) OnRadialSpotClick(s, e); else OnPaletteSpotClick(s, e);
    }

    private async void OnRadialSpotClick(object? s, RoutedEventArgs e)
    {
        try
        {
            var vm = Vm;
            if (vm == null) { AppLog.Warn("Radial menu settings: the page has no view model, so the editor wasn't opened."); return; }
            if (TopLevel.GetTopLevel(this) is not Window owner) { AppLog.Warn("Radial menu settings: no window to open the editor in."); return; }
            await vm.EditRadialMenuAsync(json => RadialMenuEditorDialog.ShowAsync(owner, json, Localizer.Te("radial.title", "Radial menu"), null, -1,
                OpenTabletArtist.Domain.AppActions.For(vm.SelectedAppBundleId),   // V33 #305: this application's actions on each slice
                w => OpenTabletArtist.Controls.MenuOnOffRow.AddTo(w, vm.RadialSwitchLabel, vm.RadialSwitchOn, on => vm.RadialSwitchOn = on)));
        }
        catch (Exception ex) { AppLog.Warn("Radial menu settings: opening the radial menu editor failed.", ex); }
    }

    private void OnCustomizeFeel(object? s, RoutedEventArgs e)
    {
        PenTab.IsChecked = true;
        FeelDetails.IsVisible = !FeelDetails.IsVisible;
    }



    private void OnAppAllTile(object? s, RoutedEventArgs e) => Vm?.SelectAllAppCommand.Execute(null);

    private void OnAppProfileTile(object? s, RoutedEventArgs e)
    {
        if (_appDragJustEnded) { _appDragJustEnded = false; return; }   // V33 #296: the drop is not a click
        if (s is Control { Tag: string bundleId })
            Vm?.SelectAppProfileCommand.Execute(bundleId);
    }

    private async void OnAppAdd(object? s, RoutedEventArgs e)
    {
        if (Vm is null) return;
        var owner = TopLevel.GetTopLevel(this) as Window ?? Helpers.Dialogs.GetMainWindow();
        if (owner is null) return;
        var chosen = await AddApplicationDialog.ShowAsync(owner);
        if (chosen.Count == 0) return;
        // Version 14: several apps at once (Command-click). The last one added ends up selected.
        foreach (var app in chosen)
            await Vm.AddApplicationAsync(app);
        ApplyLanguage();
    }

    // V33 #297: right-click an application's tile › Remove {name} from the list (asks first, like −).
    private async void OnAppTileRemove(object? s, RoutedEventArgs e)
    {
        if (Vm is null || s is not Control { Tag: string bundleId }) return;
        await Vm.RemoveAppAsync(bundleId);
        ApplyLanguage();
    }

    // ── V33 #296 (Digital Groceries 3 Dec 2026: "rearrange the order of the applications by dragging the icons to where they want
    // them in the list of applications"): press a tile and move the pointer more than a few points: the tile follows along the
    // row (the others make room) and stays where it is let go; the new order is saved. A press without moving is a normal click.
    const double AppDragStart = 8;
    Point? _appDragFrom;
    AppProfileTile? _appDragTile;
    bool _appDragging, _appDragJustEnded;

    void HookAppDrag()
    {
        const RoutingStrategies both = RoutingStrategies.Tunnel | RoutingStrategies.Bubble;
        AppTilesHost.AddHandler(PointerPressedEvent, OnAppDragPressed, both, handledEventsToo: true);
        AppTilesHost.AddHandler(PointerMovedEvent, OnAppDragMoved, both, handledEventsToo: true);
        AppTilesHost.AddHandler(PointerReleasedEvent, OnAppDragReleased, both, handledEventsToo: true);
        AppTilesHost.AddHandler(PointerCaptureLostEvent, (_, _) => EndAppDrag(save: _appDragging), both, handledEventsToo: true);
    }

    void OnAppDragPressed(object? s, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(AppTilesHost).Properties.IsLeftButtonPressed) return;
        _appDragTile = (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<Control>()
            .Select(c => c.DataContext).OfType<AppProfileTile>().FirstOrDefault();
        _appDragFrom = _appDragTile == null ? null : e.GetPosition(AppTilesHost);
        _appDragging = false;
    }

    void OnAppDragMoved(object? s, PointerEventArgs e)
    {
        if (_appDragTile is not { } tile || _appDragFrom is not { } from || Vm is null) return;
        var at = e.GetPosition(AppTilesHost);
        if (!_appDragging)
        {
            if (Math.Abs(at.X - from.X) < AppDragStart && Math.Abs(at.Y - from.Y) < AppDragStart) return;
            _appDragging = true;
            e.Pointer.Capture(AppTilesHost);
            AppTilesHost.Cursor = new Cursor(StandardCursorType.SizeWestEast);
        }
        var list = Vm.AppProfiles;
        var now = list.IndexOf(tile);
        var to = AppDropIndex(at.X, tile);
        if (now >= 0 && to != now) list.Move(now, to);
        e.Handled = true;
    }

    void OnAppDragReleased(object? s, PointerReleasedEventArgs e)
    {
        if (!_appDragging) { _appDragTile = null; _appDragFrom = null; return; }
        e.Handled = true;
        e.Pointer.Capture(null);
        EndAppDrag(save: true);
    }

    void EndAppDrag(bool save)
    {
        var tile = _appDragTile;
        var was = _appDragging;
        _appDragTile = null; _appDragFrom = null; _appDragging = false;
        AppTilesHost.Cursor = null;
        if (!was || tile == null || Vm is null) return;
        _appDragJustEnded = true;
        Dispatcher.UIThread.Post(() => _appDragJustEnded = false, DispatcherPriority.Background);
        if (save) Vm.MoveApp(tile.BundleId, Vm.AppProfiles.IndexOf(tile));
    }

    /// <summary>Where the dragged tile goes for a pointer at <paramref name="x"/> (in the row): after every other tile whose middle is
    /// left of the pointer.</summary>
    internal int AppDropIndex(double x, AppProfileTile dragged)
    {
        if (Vm is null) return 0;
        int index = 0;
        for (int i = 0; i < Vm.AppProfiles.Count; i++)
        {
            if (ReferenceEquals(Vm.AppProfiles[i], dragged)) continue;
            if (AppTilesHost.ContainerFromIndex(i) is not Control c) continue;
            var mid = c.TranslatePoint(new Point(c.Bounds.Width / 2, 0), AppTilesHost);
            if (mid is { } m && m.X < x) index++;
        }
        return index;
    }

    private async void OnAppRemove(object? s, RoutedEventArgs e)
    {
        if (Vm is null) return;
        await Vm.RemoveSelectedAppCommand.ExecuteAsync(null);
        ApplyLanguage();
    }

    /// <summary>V36: Options… now lives in the window's top row (MainWindow.OnNavOptions).</summary>
    public void OpenOptions() => OnBottomOptions(null, new RoutedEventArgs());

    private void OnBottomOptions(object? s, RoutedEventArgs e)
    {
        if (CalibrationTab.IsVisible || Vm?.HasAreaMapping == true) CalibrationTab.IsChecked = true; else AboutTab.IsChecked = true;
    }
    // R18: '?' opens the in-app user manual (no upstream link).
    private void OnBottomHelp(object? s, RoutedEventArgs e) => ManualWindow.ShowManual();
    private void OnBottomReport(object? s, RoutedEventArgs e) => _ = ReportWindow.OpenAsync("tablet page");

    // Build N.1: Wacom-like "Default" buttons. Always confirm; they edit like any change (no extra save).
    private async void OnRingDefault(object? s, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        if (await OpenTabletArtist.Helpers.Dialogs.ShowConfirmAsync("Reset Touch Ring?",
                "Put the four ring modes (names, functions, speeds and keys) back to the defaults? Your other settings are not touched."))
            await vm.ResetTouchRingToDefaultsAsync();
    }

    // ── TASKS #212 part 6: "Set up your tablet's buttons?" for a tablet the app has not mapped yet ──

    internal static string KeyOfferTitle => OpenTabletArtist.Services.Localizer.Te("keymap.offer.title", "Set up your tablet's buttons?");
    internal static string KeyOfferBody => OpenTabletArtist.Services.Localizer.Te("keymap.offer.body",
        "The app can learn where each button sits on your tablet. It lights one drawn key at a time and you press that key on the tablet. "
        + "It takes about a minute. You can also do it later: \"Set up my buttons\" is on the ExpressKeys page.");

    private Task<bool> AskSetUpButtonsAsync() => OpenTabletArtist.Helpers.Dialogs.ShowConfirmAsync(KeyOfferTitle, KeyOfferBody,
        OpenTabletArtist.Services.Localizer.Te("keymap.offer.yes", "Set up now"),
        OpenTabletArtist.Services.Localizer.Te("keymap.offer.no", "Later"));

    private void OnVmChangedForKeyOffer(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TabletDetailViewModel.IsTabletDetected)) OfferKeyMappingSoon();
    }

    // After the page has settled, so the question never opens while the page is still being put together.
    private void OfferKeyMappingSoon() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        if (Vm is { } vm && !OpenTabletArtist.Helpers.InWindowSheet.IsOpen) _ = vm.OfferKeyMappingAsync();
    }, Avalonia.Threading.DispatcherPriority.Background);

    private async void OnKeysDefault(object? s, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        if (await OpenTabletArtist.Helpers.Dialogs.ShowConfirmAsync("Reset ExpressKeys?",
                "Clear every ExpressKey action? Your other settings are not changed."))
            await vm.ResetExpressKeysToDefaultsAsync();
    }

    private void OnTabKeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (!e.Handled && TryNudgePatch(e)) { e.Handled = true; return; }
        if (e.Handled || e.KeyModifiers != Avalonia.Input.KeyModifiers.None) return;
        if (e.Key is not (Avalonia.Input.Key.Up or Avalonia.Input.Key.Down)) return;
        if (e.Source is TextBox or Slider or ComboBox or ListBox or NumericUpDown) return;
        if (e.Source is Avalonia.Visual v && Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<ComboBox>(v) != null) return;
        var tab = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(this).OfType<ScrollViewer>()
            .FirstOrDefault(s => s.Classes.Contains("tabScroll") && s.IsEffectivelyVisible);
        if (tab == null || tab.Extent.Height <= tab.Viewport.Height) return;
        if (e.Key == Avalonia.Input.Key.Down) tab.LineDown(); else tab.LineUp();
        e.Handled = true;
    }

    /// <summary>V36 item 48 M2 (the owner's test 23 Dec 2026): on the Mapping tab, the arrow keys move the chosen patch 1 screen pixel,
    /// or 10 with Shift; a held key keeps moving it (the key repeats). Not while typing in a box or using a slider or list: there the arrows
    /// keep their own job. Before the tab's own Up/Down scrolling.</summary>
    private bool TryNudgePatch(Avalonia.Input.KeyEventArgs e)
    {
        if (MappingTab.IsChecked != true || Vm is not { HasChosenPatch: true } vm) return false;
        if (e.KeyModifiers is not (Avalonia.Input.KeyModifiers.None or Avalonia.Input.KeyModifiers.Shift)) return false;
        if (e.Source is TextBox or Slider or ComboBox or ListBox or NumericUpDown) return false;
        double step = e.KeyModifiers == Avalonia.Input.KeyModifiers.Shift ? 10 : 1;
        (double dx, double dy) = e.Key switch
        {
            Avalonia.Input.Key.Left => (-step, 0d), Avalonia.Input.Key.Right => (step, 0d),
            Avalonia.Input.Key.Up => (0d, -step), Avalonia.Input.Key.Down => (0d, step),
            _ => (double.NaN, double.NaN),
        };
        return !double.IsNaN(dx) && vm.NudgeChosenPatch(dx, dy);
    }

    private void OnTabKeyUp(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (e.Key is Avalonia.Input.Key.Left or Avalonia.Input.Key.Right or Avalonia.Input.Key.Up or Avalonia.Input.Key.Down) Vm?.EndPatchNudge();
    }

    private TabletDetailViewModel? Vm => DataContext as TabletDetailViewModel;

    /// <summary>The tab rail's currently-visible tab buttons, in order (#437: the screenshot sweep checks
    /// each in turn to capture every sub-tab of a connected tablet).</summary>
    public IReadOnlyList<RadioButton> VisibleTabButtons() =>
        TabRail.Children.OfType<RadioButton>().Where(r => r.IsVisible).ToList();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        HookListToDrawing();
        base.OnAttachedToVisualTree(e);

        // Health-issue "Fix" deep-link: open on the tab that carries the fix (e.g. Display Mapping for an
        // off-screen mapping) instead of the default About tab. Also handle a request that arrives while
        // the page is already shown (re-navigation wouldn't re-attach the view).
        if (Vm != null) Vm.TabRequested += OnTabRequested;
        if (Vm != null) Vm.UseMyHoldNeedsPen += OnUseMyHoldNeedsPen;
        // V30 #200 B3: a key, ring or strip with nothing on it that the user presses while this window is in front opens its card.
        if (Vm != null)
        {
            Vm.UnsetControlUsed += OnUnsetControlUsed;
            Vm.IsAppInFront = () => TopLevel.GetTopLevel(this) is Window { IsActive: true };
            // TASKS #212: "Set up my buttons" opens as a sheet in this window; keys a broken run left off come back on.
            Vm.ShowKeyMapping = sheet => TopLevel.GetTopLevel(this) is Window w
                ? KeyMappingDialog.ShowAsync(w, sheet)
                : System.Threading.Tasks.Task.FromResult<OpenTabletArtist.Domain.KeyOrderMap?>(null);
            _ = Vm.RestoreKeysAfterBrokenMappingAsync();
            // Part 6: a connected tablet nobody has mapped yet gets the question once (only in the app's own window,
            // and never on top of another sheet).
            if (TopLevel.GetTopLevel(this) is MainWindow)
            {
                Vm.AskSetUpButtons = AskSetUpButtonsAsync;
                Vm.PropertyChanged += OnVmChangedForKeyOffer;
                OfferKeyMappingSoon();
            }
        }
        // Version 16: the page re-opens on the Pen tile (its XAML default), but PenToolActive lives on the view
        // model and still held the last visit's Functions or More choice, so the Pen / Eraser / Mapping tabs
        // stayed hidden until the Pen tile was clicked again. Bring them back with the tile.
        if (Vm != null && (ToolPenButton.IsChecked == true || !string.IsNullOrEmpty(Vm.SelectedPenKey)))
            Vm.PenToolActive = true;
        if (Vm?.ConsumePendingTab() is { } pending) SelectTab(pending);
        // Version 14: a new pen that comes near gets its tile while the page is open.
        if (PerAppBindingRuntime.Shared is { } runtime) runtime.PenSeen += OnPenSeen;
        Vm?.LoadPenProfiles();

        _screens = TopLevel.GetTopLevel(this)?.Screens;
        if (_screens != null) _screens.Changed += OnScreensChanged;
        // Quiet login / early DataLoaded may have built this VM with an empty display list (MainWindow
        // unset). Re-enumerate now that we are in a live visual tree with Screens.
        Vm?.RefreshDisplaysCommand.Execute(null);
        MappingTab.IsCheckedChanged += OnMappingTabChanged;
        // Live device-report stream feeds the aux-button highlight (Buttons tab) and the wheel gauge
        // (Wheels tab), so watch those tabs.
        ButtonsTab.IsCheckedChanged += OnLiveTabChanged;
        WheelsTab.IsCheckedChanged += OnLiveTabChanged;
        // V36 item 48 T4 (the owner's test 23 Dec 2026: "The pen graphic does not move when the pen moves"): the Tilt & rotation tab's pen
        // picture and the Touch tab's finger dots follow the same live stream, so those tabs keep it on too.
        TiltTab.IsCheckedChanged += OnLiveTabChanged;
        TouchTab.IsCheckedChanged += OnLiveTabChanged;
        UpdateLiveInput(); // start now if we opened on a live tab

        // Interactive active-area edits from the diagram → persist through the VM (#199).
        ActiveAreaDiagramControl.AreaCommitted += OnActiveAreaCommitted;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (Vm != null) Vm.TabRequested -= OnTabRequested;
        if (Vm != null) Vm.UseMyHoldNeedsPen -= OnUseMyHoldNeedsPen;
        if (Vm != null) { Vm.UnsetControlUsed -= OnUnsetControlUsed; Vm.IsAppInFront = () => false; Vm.ShowKeyMapping = null; Vm.AskSetUpButtons = null; Vm.PropertyChanged -= OnVmChangedForKeyOffer; }
        if (PerAppBindingRuntime.Shared is { } runtime) runtime.PenSeen -= OnPenSeen;
        if (_screens != null) { _screens.Changed -= OnScreensChanged; _screens = null; }
        ButtonsTab.IsCheckedChanged -= OnLiveTabChanged;
        WheelsTab.IsCheckedChanged -= OnLiveTabChanged;
        TiltTab.IsCheckedChanged -= OnLiveTabChanged;
        TouchTab.IsCheckedChanged -= OnLiveTabChanged;
        MappingTab.IsCheckedChanged -= OnMappingTabChanged;
        ActiveAreaDiagramControl.AreaCommitted -= OnActiveAreaCommitted;
        Vm?.StopLiveInput();
    }

    private void OnActiveAreaCommitted(object? sender, ActiveAreaEdit e) =>
        _ = Vm?.CommitActiveArea(e.Width, e.Height, e.CenterX, e.CenterY);

    // Calibration report moved off the tab into a dialog (#500/#501): open it over this window, bound to
    // the same VM so its report bindings resolve.
    private void OnViewCalibrationReport(object? sender, RoutedEventArgs e)
    {
        if (Vm is { } vm && TopLevel.GetTopLevel(this) is Window owner)
            _ = CalibrationReportDialog.ShowAsync(owner, vm);
    }

    /// <summary>Start the density picked in the calibrate button's flyout, and close it behind you.
    /// A Click handler rather than a Command binding: the flyout's contents live in a popup outside this
    /// view's visual tree, so <c>$parent[ItemsControl]</c> cannot reach the page's command from in
    /// there — the same reason the preset rows use handlers.</summary>
    private void OnStartCalibrationChoice(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: CalibrationModeChoice choice }) return;
        CalibrateChevron.Flyout?.Hide(); // the flyout this button lives in belongs to the chevron
        Vm?.StartCalibrationCommand.Execute(choice);
    }

    private static readonly FilePickerFileType CalibrationFileType =
        new("Calibration") { Patterns = new[] { "*.json" } };

    // #545: export/import this tablet's calibration. The VM builds/consumes the JSON (pure); the file
    // picker lives here because it needs the window's StorageProvider.
    private async void OnExportCalibration(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null) return;

        var json = vm.BuildCaptureJson();
        if (json is null) return; // vm set CaptureStatus explaining why

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export calibration",
            SuggestedFileName = vm.SuggestedCaptureFileName,
            DefaultExtension = "json",
            FileTypeChoices = new[] { CalibrationFileType },
        });

        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path)) return; // cancelled

        try
        {
            await File.WriteAllTextAsync(path, json);
            vm.NoteCaptureExported(path);
        }
        catch (Exception ex)
        {
            vm.CaptureStatus = $"Couldn't write the file: {ex.Message}";
        }
    }

    private async void OnImportCalibration(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null) return;

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import calibration",
            AllowMultiple = false,
            FileTypeFilter = new[] { CalibrationFileType },
        });

        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path)) return; // cancelled

        try
        {
            var json = await File.ReadAllTextAsync(path);
            await vm.ImportCalibrationAsync(json, Path.GetFileName(path));
        }
        catch (Exception ex)
        {
            vm.CaptureStatus = $"Couldn't read the file: {ex.Message}";
        }
    }

    private void OnScreensChanged(object? sender, EventArgs e) =>
        Vm?.RefreshDisplaysCommand.Execute(null);

    private void OnMappingTabChanged(object? sender, RoutedEventArgs e)
    {
        if (MappingTab.IsChecked == true)
            Vm?.RefreshDisplaysCommand.Execute(null);
    }

    /// <summary>Version 29 (Setting search): open a Tool tile and one of its tabs by their names
    /// ("ToolPenButton", "PenTab"), and, when given, a details panel that starts closed ("FeelDetails").
    /// False when a name isn't on this page (an index older than the page).</summary>
    public bool OpenSearchPlace(string tool, string tab, string? panel = null)
    {
        // V29 #180 (Digital Groceries' mockup 21 Nov): the Eraser tab became the Pen page with "Eraser Feel" chosen. Its routes (and
        // older search results) open the Pen page with the eraser's settings; "PenTab" shows the tip's.
        bool eraser = tab == "EraserTab";
        if (eraser) { tab = "PenTab"; if (panel == "EraserFeelDetails") panel = "FeelDetails"; }
        var tile = this.FindControl<RadioButton>(tool);
        var pivot = this.FindControl<RadioButton>(tab);
        if (tile is null || pivot is null || !ReferenceEquals(tile, ToolFunctionsButton) && !ReferenceEquals(tile, ToolPenButton)
            && !ReferenceEquals(tile, ToolMoreButton)) return false;
        SelectTool(tile);
        pivot.IsChecked = true;
        if (ReferenceEquals(pivot, PenTab)) (eraser ? EraserFeelChip : TipFeelChip).IsChecked = true;
        if (panel is null) return true;
        if (this.FindControl<Control>(panel) is not { } details) return false;
        details.IsVisible = true;
        return true;
    }

    // A deep-link arriving while the page is already shown — clear the pending flag (we're handling it
    // live) and switch tabs.
    private void OnTabRequested(TabletDetailTab tab)
    {
        Vm?.ConsumePendingTab();
        SelectTab(tab);
    }

    /// <summary>V30 #200 B3: open the tab that holds the control and scroll its card into view (its line says it does nothing yet).</summary>
    private void OnUnsetControlUsed(TabletDetailTab tab, ButtonBinding b)
    {
        SelectTab(tab);
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            Control? card = tab == TabletDetailTab.ExpressKeys
                ? AuxKeysList.ContainerFromItem(b)
                : Vm?.Wheels.FirstOrDefault(w => ReferenceEquals(w.Clockwise, b) || ReferenceEquals(w.CounterClockwise, b)
                        || w.Buttons.Any(x => ReferenceEquals(x, b))) is { } wheel ? WheelsList.ContainerFromItem(wheel) : null;
            card?.BringIntoView();
        }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    // Check the RadioButton for a deep-linked tab. Its content ScrollViewer is gated on IsChecked, so
    // checking the tab shows it (and unchecks whatever was selected — they share the rail's group).
    private void SelectTab(TabletDetailTab tab)
    {
        switch (tab)
        {
            case TabletDetailTab.DisplayMapping: MappingTab.IsChecked = true; break;
            case TabletDetailTab.ExpressKeys: SelectTool(ToolFunctionsButton); ButtonsTab.IsChecked = true; break;   // V30 #200 B2
            case TabletDetailTab.Wheels: SelectTool(ToolFunctionsButton); WheelsTab.IsChecked = true; break;   // V30 #200 B3
            // R13: the pressure curve's one home is Tablet › Pen › Feel details (Pen › Pressure is gone).
            case TabletDetailTab.PenTilt:
            case TabletDetailTab.PenBehavior:
            case TabletDetailTab.PenInputs:
                SelectTool(ToolPenButton); PenTab.IsChecked = true; break;
            case TabletDetailTab.PenDynamics:
                SelectTool(ToolPenButton); PenTab.IsChecked = true; FeelDetails.IsVisible = true; break;
            // R14: every pen deep-link (behaviour, inputs, tilt) lands on Tablet › Pen; the PEN page is gone.
        }
    }

    /// <summary>V36 item 48 T3: Return in a Tilt &amp; rotation value box applies the typed number at once (leaving the box does too, through
    /// the binding); Escape puts the current value back. The box then shows the real value (clamped, or the old one if it wasn't a number).</summary>
    private void HookTypedTiltBoxes()
    {
        foreach (var (name, get, set) in new (string, Func<TabletDetailViewModel, string>, Action<TabletDetailViewModel, string>)[]
        {
            ("TiltSensitivityBox", v => v.TiltSensitivityText, (v, t) => v.TiltSensitivityText = t),
            ("TiltOffsetBox", v => v.TiltOffsetText, (v, t) => v.TiltOffsetText = t),
            ("RotationOffsetBox", v => v.RotationOffsetText, (v, t) => v.RotationOffsetText = t),
        })
        {
            if (this.FindControl<TextBox>(name) is not { } box) { AppLog.Warn($"Tilt & rotation: the {name} is missing."); continue; }
            box.AddHandler(InputElement.KeyDownEvent, (_, e) =>
            {
                if (Vm is not { } vm) return;
                if (e.Key is Key.Enter or Key.Return) { set(vm, box.Text ?? ""); box.Text = get(vm); box.SelectAll(); e.Handled = true; }
                else if (e.Key == Key.Escape) { box.Text = get(vm); box.SelectAll(); e.Handled = true; }
            }, RoutingStrategies.Tunnel);
        }
    }

    /// <summary>V36 item 48: "Use how I hold the pen" pressed before the pen reported a tilt: show its tooltip (what to do) for a few seconds.</summary>
    private void OnUseMyHoldNeedsPen()
    {
        if (this.FindControl<Button>("TiltUseHoldButton") is not { } b) return;
        ToolTip.SetIsOpen(b, true);
        Avalonia.Threading.DispatcherTimer.RunOnce(() => ToolTip.SetIsOpen(b, false), TimeSpan.FromSeconds(4));
    }

    private void OnLiveTabChanged(object? sender, RoutedEventArgs e) => UpdateLiveInput();

    private void UpdateLiveInput()
    {
        if (Vm is not { } vm) return;
        if (ButtonsTab.IsChecked == true || WheelsTab.IsChecked == true || PenTab.IsChecked == true || TiltTab.IsChecked == true || TouchTab.IsChecked == true)
            vm.StartLiveInput();
        else vm.StopLiveInput();
    }

    // ── 19 Dec 2026: the screens list beside the Mapping drawing (DisplayRow) ──
    void OnDisplayNamePressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not ViewModels.DisplayRow row) return;
        if (e.GetCurrentPoint(sender as Control).Properties.IsRightButtonPressed) row.BeginEdit();
        else row.SelectCommand.Execute(null);
        e.Handled = true;
    }

    void OnDisplayNameKeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if ((sender as Control)?.DataContext is not ViewModels.DisplayRow row) return;
        if (e.Key == Avalonia.Input.Key.Enter || e.Key == Avalonia.Input.Key.Return) { row.EndEdit(keep: true); e.Handled = true; }
        else if (e.Key == Avalonia.Input.Key.Escape) { row.EndEdit(keep: false); e.Handled = true; }
    }

    void OnDisplayNameLostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ViewModels.DisplayRow row) row.EndEdit(keep: true);
    }

    void OnDisplayNameBoxShown(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBox box)
            box.PropertyChanged += (_, a) =>
            {
                if (a.Property == Visual.IsVisibleProperty && box.IsVisible)
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => { box.Focus(); box.SelectAll(); });
            };
    }

    void OnOneDisplayPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        if (DataContext is ViewModels.TabletDetailViewModel vm) vm.AllDisplaysSwitch = false;
        e.Handled = true;
    }

    void OnAllDisplaysPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        if (DataContext is ViewModels.TabletDetailViewModel vm) vm.AllDisplaysSwitch = true;
        e.Handled = true;
    }

    // 19 Dec 2026: the screens list starts level with the top of the drawn screens.
    bool _listFollowsDrawing;
    void HookListToDrawing()
    {
        if (_listFollowsDrawing || ScreenDiagram == null || DisplayList == null) return;
        _listFollowsDrawing = true;
        ScreenDiagram.DisplaysTopChanged += top => DisplayList.Margin = new Thickness(0, Math.Max(0, top), 0, 0);
        ScreenDiagram.DrawingBottomChanged += bottom =>
        {
            if (ScreenAreaBlock != null) ScreenAreaBlock.Margin = new Thickness(0, 12, 0, Math.Max(0, ScreenDiagram.Bounds.Height - bottom));
        };
        if (ScreenAreaWords != null) ScreenAreaWords.LayoutUpdated += (_, _) => FitScreenAreaLabel();
    }

    /// <summary>Version 35 (Digital Groceries' 3a7 test, 19 Dec 2026: "SCREEN AREA font isnt big enough to reach the end of the One Display
    /// and All Displays"): as in the mockup, the SCREEN AREA label runs from the switch's left edge to the words' right edge, in every
    /// language. Its font size is set from the measured widths (desired sizes, so the result can't feed back into itself).</summary>
    internal void FitScreenAreaLabel()
    {
        if (LblScreenArea == null || AllDisplaysSwitch == null || ScreenAreaWords == null) return;
        if (!ScreenAreaWords.IsMeasureValid || ScreenAreaWords.DesiredSize.Width <= 0) return;
        double target = AllDisplaysSwitch.DesiredSize.Width + 8 + ScreenAreaWords.DesiredSize.Width;   // 8 = the grid's ColumnSpacing
        var probe = new TextBlock
        {
            Text = LblScreenArea.Text, FontWeight = LblScreenArea.FontWeight, FontFamily = LblScreenArea.FontFamily,
            FontStyle = LblScreenArea.FontStyle, LetterSpacing = LblScreenArea.LetterSpacing, FontSize = 100,
        };
        probe.Measure(Size.Infinity);
        if (probe.DesiredSize.Width <= 0) return;
        double size = Math.Floor(100 * target / probe.DesiredSize.Width * 10) / 10;   // a tenth down, so it never grows the column
        size = Math.Clamp(size, 11, 40);
        if (Math.Abs(LblScreenArea.FontSize - size) > 0.05) LblScreenArea.FontSize = size;
    }

    private void AlignToDrawing()
    {
        if (ActiveAreaDiagramControl.TabletOutlineRect() is not { } r) return;
        double inset = Math.Max(0, ActiveAreaDiagramControl.Bounds.Width - r.Right);
        var m = new Thickness(0, 0, inset, 0);
        if (Math.Abs(MapRotationPanel.Margin.Right - inset) > 0.5) MapRotationPanel.Margin = m;
        if (Math.Abs(PatchColumn.Margin.Right - inset) > 0.5) PatchColumn.Margin = m;
    }
}
