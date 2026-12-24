using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using OpenTabletArtist.Controls;
using OpenTabletArtist.Domain;
using OpenTabletArtist.ViewModels;

namespace OpenTabletArtist.Views;

/// <summary>
/// The radial menu editor sheet (TASKS #42): the ring on the left (click a slice), its settings on the right,
/// menu size and Reset at the bottom. Opens inside the main window like every other dialog (Version 19).
/// </summary>
public sealed class RadialMenuEditorDialog : Window
{
    /// <summary>Control names the layout tests look for.</summary>
    public const string FooterName = "RadialEditorFooter", AreaName = "RadialEditorArea";
    /// <summary>The ring never shrinks below this (px); in a smaller window the area scrolls instead (TASKS #60).</summary>
    public const double MinPieDiameter = 220;

    private readonly TaskCompletionSource<string?> _result = new();

    public RadialMenuEditorDialog() : this(new RadialMenuEditorViewModel(null, "Radial menu")) { }   // designer

    public RadialMenuEditorDialog(RadialMenuEditorViewModel vm)
    {
        DataContext = vm;
        Title = vm.Heading;
        Width = 1000;
        Height = 830;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this[!BackgroundProperty] = new DynamicResourceExtension("BgBaseBrush");
        Content = Build(vm);
        vm.CloseRequested += () => { _result.TrySetResult(vm.Result); Close(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { vm.CancelCommand.Execute(null); e.Handled = true; } };
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _result.TrySetResult((DataContext as RadialMenuEditorViewModel)?.Result);
    }

    /// <summary>Open the editor over <paramref name="owner"/>; returns the new menu (JSON) or null on Cancel.</summary>
    public static Task<string?> ShowAsync(Window owner, string menuJson, string title) =>
        ShowAsync(owner, menuJson, title, null, -1);

    /// <summary>As above, opened on slice <paramref name="slice"/> of the ring reached by <paramref name="path"/>.</summary>
    public static async Task<string?> ShowAsync(Window owner, string menuJson, string title, System.Collections.Generic.IReadOnlyList<int>? path, int slice,
        OpenTabletArtist.Domain.AppActionList? actions = null, Action<Window>? decorate = null)
    {
        var vm = new RadialMenuEditorViewModel(menuJson, title, actions);
        if (slice >= 0) vm.GoTo(path ?? Array.Empty<int>(), slice);
        var dialog = new RadialMenuEditorDialog(vm);
        decorate?.Invoke(dialog);   // V36 item 57: the Off/On switch row (MenuOnOffRow)
        vm.PickKeystroke = initial => BindingEditorDialog.ShowAsync(owner, initial, vm.Heading + " · " + vm.SliceCaption);
        vm.PickApp = () => PickAppAsync(owner);
        await OpenTabletArtist.Helpers.InWindowSheet.ShowDialogAsync(dialog, owner);
        return await dialog._result.Task;
    }

    internal static async Task<string?> PickAppAsync(Window owner)
    {
        // V35 3a7 test A9 (Digital Groceries, 19 Dec 2026: "When I choose app the tablet app still shows «No app chosen yet»"): an .app is a
        // folder, and Avalonia's file picker turns the chosen path into a folder item and then keeps only files (Avalonia.Native
        // StorageProviderApi.OpenFileDialog: items.OfType<IStorageFile>()), so the app the user picked came back as nothing. On the Mac
        // the picker is now macOS's own open panel, asked for apps (MacAppPicker).
        var title = Services.Localizer.Te("radial.choose_app", "Choose app…");
        if (Services.MacAppPicker.Pick(title) is { } mac)
        {
            if (!mac.Ran) { Services.AppLog.Warn("Choose app: macOS's open panel could not be shown; using the app's own picker."); }
            else if (mac.Path == null) { Services.AppLog.Info("Choose app: closed without an app."); return null; }
            else if (IsApp(mac.Path)) return mac.Path.TrimEnd('/');
            else { Services.AppLog.Info($"Choose app: '{mac.Path}' is not an app (no .app or no Contents/Info.plist), so it was not used (#346)."); return null; }
        }
        var top = TopLevel.GetTopLevel(owner);
        if (top?.StorageProvider == null) return null;
        IStorageFolder? start = null;
        try { start = await top.StorageProvider.TryGetFolderFromPathAsync("/Applications"); } catch (Exception) { }
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Services.Localizer.Te("radial.choose_app", "Choose app…"),
            AllowMultiple = false,
            SuggestedStartLocation = start,
            // V35 #346 (Digital Groceries' build 1 test, 16 Dec 2026: every app greyed out): an .app is a folder (bundle). The pattern
            // alone becomes a type made from the extension, which macOS counts as a plain file, so no app could be chosen. Ask macOS for
            // apps by its own type IDs (Grok Bot: both, the second covers apps that aren't bundles). V35 #346b (build 2, still greyed
            // out): no "*.app" pattern, because Avalonia's Mac picker uses a filter's extensions FIRST and then skips its type IDs
            // (native StorageProvider.mm: 'if (!typeCompleted && ...)'), so the pattern hid the type IDs. The app is Mac only.
            FileTypeFilter = new[] { AppsFileType },
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (path == null) { Services.AppLog.Info($"Choose app: the picker gave back no file ({files.Count} items)."); return null; }
        if (IsApp(path)) return path.TrimEnd('/');
        Services.AppLog.Info($"Choose app: '{path}' is not an app (no .app or no Contents/Info.plist), so it was not used (#346).");
        return null;
    }

    /// <summary>The file type for "Choose app…" (V35 #346).</summary>
    internal static FilePickerFileType AppsFileType { get; } = new("Apps")
    {
        AppleUniformTypeIdentifiers = new[] { "com.apple.application-bundle", "com.apple.application" },
    };

    /// <summary>V35 #346 (Grok Bot): a real app: the name ends in .app and it has Contents/Info.plist, so a folder that only has an
    /// .app name is not taken.</summary>
    internal static bool IsApp(string path)
    {
        var p = path.TrimEnd('/');
        return p.EndsWith(".app", StringComparison.OrdinalIgnoreCase)
            && System.IO.File.Exists(System.IO.Path.Combine(p, "Contents", "Info.plist"));
    }

    private static Control Build(RadialMenuEditorViewModel vm)
    {
        TextBlock Caption(string text) => new()
        {
            Text = text, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0),
            [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("TextMutedBrush"),
        };

        // Heading
        var heading = new StackPanel { Spacing = 3, Margin = new Thickness(0, 0, 0, 14) };
        // V29 #177 (Digital Groceries 20 Nov ~20:10: "there are 3 instances of the same text in this app page? It doesnt make any sense. Leave
        // just one 'Radial Menu'"): the window title says it; the big "Radial menu · <title>" line is gone.
        heading.Children.Add(new TextBlock
        {
            Text = vm.HelpText, TextWrapping = TextWrapping.Wrap,
            [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("TextMutedBrush"),
        });
        DockPanel.SetDock(heading, Dock.Top);

        // Left: where we are, the ring, Back
        var pie = new RadialMenuPie { Interactive = true, Cursor = new Cursor(StandardCursorType.Hand) };
        pie[!RadialMenuPie.LabelsProperty] = new Binding(nameof(vm.Labels));
        pie[!RadialMenuPie.SetFlagsProperty] = new Binding(nameof(vm.SetFlags));
        pie[!RadialMenuPie.SubmenuFlagsProperty] = new Binding(nameof(vm.SubmenuFlags));
        pie[!RadialMenuPie.SelectedProperty] = new Binding(nameof(vm.SelectedSlice));
        pie[!RadialMenuPie.TransparencyProperty] = new Binding(nameof(vm.Transparency));   // live preview of the transparency
        pie.SliceClicked += vm.SelectSlice;
        pie.CentreClicked += vm.ExplainCentre;   // v27: the four inner icons explain themselves; they do not select a slice
        // TASKS #60: the ring has the size the slider says (live preview) but never more than the free space, and never less than
        // MinPieDiameter (smaller windows scroll instead). The old fixed 470 x 470 box was taller than the area in a 1100x720 window.
        // V31 (task list L7.23): embossed like the picture on the Pen page - a thin ring just outside the menu, light at the
        // top left and dark at the bottom right
        var pieRim = new OpenTabletArtist.Controls.EmbossRing { Name = "PieRim", Margin = new Thickness(-OpenTabletArtist.Controls.EmbossRing.Gap), Fills = true,
            [!OpenTabletArtist.Controls.EmbossRing.BrushProperty] = new DynamicResourceExtension("EmbossRingBrush"),
            [!OpenTabletArtist.Controls.EmbossRing.EdgeBrushProperty] = new DynamicResourceExtension("EmbossRingEdgeBrush") };
        var pieBox = new PieFit { Child = new Panel { Children = { pieRim, pie } }, MinDiameter = MinPieDiameter };
        pieBox[!PieFit.PreferredProperty] = new Binding(nameof(vm.PreviewDiameter));
        var where = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
        where[!TextBlock.TextProperty] = new Binding(nameof(vm.Where));
        var back = new Button { Content = vm.BackLabel, Command = vm.BackCommand, Padding = new Thickness(12, 6) };
        back[!Visual.IsVisibleProperty] = new Binding(nameof(vm.InSubmenu));
        var centreHint = new TextBlock
        {
            Name = "CentreHint", FontSize = 12, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            [!TextBlock.ForegroundProperty] = new DynamicResourceExtension("TextMutedBrush"),
        };
        centreHint[!TextBlock.TextProperty] = new Binding(nameof(vm.CentreHint));
        centreHint[!Visual.IsVisibleProperty] = new Binding(nameof(vm.HasCentreHint));
        var left = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto"), RowSpacing = 10, MinWidth = MinPieDiameter };
        Grid.SetRow(where, 0); Grid.SetRow(pieBox, 1); Grid.SetRow(centreHint, 2); Grid.SetRow(back, 3);
        left.Children.Add(where);
        left.Children.Add(pieBox);
        left.Children.Add(centreHint);
        left.Children.Add(back);

        // Right: the selected slice
        var right = new StackPanel { Spacing = 6, Margin = new Thickness(24, 0, 0, 0), MinWidth = 380, VerticalAlignment = VerticalAlignment.Top };
        var sliceCaption = new TextBlock { FontSize = 16, FontWeight = FontWeight.SemiBold };
        sliceCaption[!TextBlock.TextProperty] = new Binding(nameof(vm.SliceCaption));
        right.Children.Add(sliceCaption);

        right.Children.Add(Caption(vm.LabelCaption));
        var label = new TextBox { MaxLength = 40, Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
        label[!TextBox.TextProperty] = new Binding(nameof(vm.SliceLabel)) { Mode = BindingMode.TwoWay };
        right.Children.Add(label);

        right.Children.Add(Caption(vm.ActionCaption));
        var action = new ComboBox { ItemsSource = vm.ActionNames, MinWidth = 280 };
        action[!Avalonia.Controls.Primitives.SelectingItemsControl.SelectedIndexProperty] = new Binding(nameof(vm.ActionIndex)) { Mode = BindingMode.TwoWay };
        right.Children.Add(action);

        // V33 #305 (Digital Groceries 3 Dec 2026: the radial menu gets "program specific commands (Logic, Reaper and so on) like the expresskeys"):
        // the application's actions and "Search tool or action", as on an ExpressKey; one pick sets the slice's keystroke and name.
        var appActions = new Button
        {
            Name = "RadialSliceActionsButton", Content = vm.ActionsButtonText, Padding = new Thickness(12, 6), Margin = new Thickness(0, 6, 0, 0),
            IsVisible = vm.HasActions, HorizontalAlignment = HorizontalAlignment.Left,
        };
        appActions.Click += (_, _) => RingActionMenu.OpenSingles(appActions, vm.Actions!, vm.ChooseActionAsync);
        right.Children.Add(appActions);
        // V33 #305: this application's own slice can go back to the shared one.
        var useAll = new Button { Name = "RadialSliceUseAllButton", Content = vm.UseAllLabel, Command = vm.UseAllCommand, Padding = new Thickness(12, 6),
            Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        useAll[!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsOwnSlice));
        right.Children.Add(useAll);

        // Keystroke
        var keysRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 6, 0, 0) };
        var keysText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold };
        keysText[!TextBlock.TextProperty] = new Binding(nameof(vm.KeysText));
        keysRow.Children.Add(keysText);
        keysRow.Children.Add(new Button { Content = vm.SetKeysLabel, Command = vm.SetKeysCommand, Padding = new Thickness(12, 6) });
        keysRow[!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsKeys));
        right.Children.Add(keysRow);

        // Mouse click
        var click = new ComboBox { ItemsSource = vm.ClickNames, MinWidth = 200, Margin = new Thickness(0, 6, 0, 0) };
        click[!Avalonia.Controls.Primitives.SelectingItemsControl.SelectedIndexProperty] = new Binding(nameof(vm.ClickIndex)) { Mode = BindingMode.TwoWay };
        click[!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsClick));
        right.Children.Add(click);

        // Submenu
        var sub = new Button { Content = vm.EditSubmenuLabel, Command = vm.EditSubmenuCommand, Padding = new Thickness(12, 6), Margin = new Thickness(0, 6, 0, 0) };
        sub[!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsSubmenu));
        right.Children.Add(sub);

        // Open an app
        var appRow = new StackPanel { Spacing = 6, Margin = new Thickness(0, 6, 0, 0) };
        var appBox = new TextBox { Watermark = "/Applications/…app" };
        appBox[!TextBox.TextProperty] = new Binding(nameof(vm.AppText)) { Mode = BindingMode.TwoWay };
        appRow.Children.Add(appBox);
        appRow.Children.Add(new Button { Content = vm.ChooseAppLabel, Command = vm.ChooseAppCommand, Padding = new Thickness(12, 6) });
        appRow[!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsOpen));
        right.Children.Add(appRow);

        // Show or hide the keyboard (V29 #177): its settings are on the Keyboard tab.
        var kbNote = new TextBlock
        {
            Text = vm.KeyboardTabNote, TextWrapping = TextWrapping.Wrap, MaxWidth = 300, Margin = new Thickness(0, 6, 0, 0),
            Name = "KeyboardTabNote",
        };
        kbNote[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("TextMutedBrush");
        kbNote[!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsKeyboard));
        right.Children.Add(kbNote);

        right.Children.Add(new Button
        {
            Content = vm.ClearSliceLabel, Command = vm.ClearSliceCommand, Padding = new Thickness(12, 6), Margin = new Thickness(0, 14, 0, 0),
        });

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto") };
        Grid.SetColumn(right, 1);
        body.Children.Add(left);
        body.Children.Add(right);

        // Footer: size, reset, save / cancel
        // v27 test (Digital Groceries 16:07): the size is set from 1 to 10 (SizeStep); the saved size stays 1-50.
        var size = new Slider { Minimum = RadialMenuDef.MinSizeStep, Maximum = RadialMenuDef.MaxSizeStep, TickFrequency = 1, IsSnapToTickEnabled = true, MinWidth = 220,
            TickPlacement = TickPlacement.BottomRight };   // V31 (L7.23): notches under every slider
        size.Classes.Add("stops");   // a notch at each of its 10 stops
        size[!Avalonia.Controls.Primitives.RangeBase.ValueProperty] = new Binding(nameof(vm.SizeStep)) { Mode = BindingMode.TwoWay };
        Avalonia.Automation.AutomationProperties.SetName(size, vm.SizeCaption);
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,Auto,Auto,*,Auto,Auto"), Margin = new Thickness(0, 14, 0, 0), Name = FooterName };
        footer.RowDefinitions = new RowDefinitions("Auto,Auto");
        void Put(Control c, int col, int row = 0) { Grid.SetColumn(c, col); Grid.SetRow(c, row); footer.Children.Add(c); }
        Put(new TextBlock { Text = vm.SizeCaption, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) }, 0);
        Put(new TextBlock { Text = vm.SizeSmall, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, 1);
        Put(size, 2);
        Put(new TextBlock { Text = vm.SizeLarge, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 0) }, 3);
        // v27 (Digital Groceries): the size is a box you can type in, the same as Menu transparency and the Pen page.
        var sizeBox = new TextBox
        {
            Width = 62, MinWidth = 0, HorizontalContentAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            FontWeight = FontWeight.SemiBold, MaxLength = 6, Margin = new Thickness(0, 0, 16, 0), Name = "SizeBox",
        };
        sizeBox.Classes.Add("lcd");   // Version 31: every number box has the one dark LCD look
        sizeBox[!TextBox.TextProperty] = new Binding(nameof(vm.SizeInput)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus };
        Avalonia.Automation.AutomationProperties.SetName(sizeBox, vm.SizeCaption + " value");
        sizeBox.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Return) { vm.SizeInput = sizeBox.Text ?? ""; sizeBox.Text = vm.SizeInput; sizeBox.SelectAll(); e.Handled = true; }
            else if (e.Key == Key.Up) { vm.SizeInput = (vm.SizeStep + 1).ToString(System.Globalization.CultureInfo.InvariantCulture); e.Handled = true; }
            else if (e.Key == Key.Down) { vm.SizeInput = (vm.SizeStep - 1).ToString(System.Globalization.CultureInfo.InvariantCulture); e.Handled = true; }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        sizeBox.LostFocus += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => sizeBox.Text = vm.SizeInput);
        Put(sizeBox, 4);
        // Menu transparency: 0 (solid) to 100 (clear), the ring on the left shows it while the slider moves.
        var transparency = new Slider { Minimum = RadialMenuDef.MinTransparency, Maximum = RadialMenuDef.MaxTransparency, TickFrequency = 1, IsSnapToTickEnabled = true, MinWidth = 220, Margin = new Thickness(0, 6, 0, 0),
            TickPlacement = TickPlacement.BottomRight };
        OpenTabletArtist.Controls.SliderNotches.SetEvery(transparency, 10);   // V31 (L7.23): a notch every 10, not at each of its 61 steps
        transparency[!Avalonia.Controls.Primitives.RangeBase.ValueProperty] = new Binding(nameof(vm.Transparency)) { Mode = BindingMode.TwoWay };
        Avalonia.Automation.AutomationProperties.SetName(transparency, vm.TransparencyCaption);
        Put(new TextBlock { Text = vm.TransparencyCaption, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 10, 0) }, 0, 1);
        Put(new TextBlock { Text = vm.TransparencySolid, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 6, 0) }, 1, 1);
        Put(transparency, 2, 1);
        Put(new TextBlock { Text = vm.TransparencyClear, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 6, 10, 0) }, 3, 1);
        // The number is a box too (TASKS #59, Digital Groceries 18:21): type 0-100 and press Enter or leave the box; Up / Down change it by 1.
        var transparencyBox = new TextBox
        {
            Width = 62, MinWidth = 0, HorizontalContentAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            FontWeight = FontWeight.SemiBold, MaxLength = 6, Margin = new Thickness(0, 6, 0, 0), Name = "TransparencyBox",
        };
        transparencyBox.Classes.Add("lcd");
        transparencyBox[!TextBox.TextProperty] = new Binding(nameof(vm.TransparencyInput)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus };
        Avalonia.Automation.AutomationProperties.SetName(transparencyBox, vm.TransparencyCaption + " value");
        transparencyBox.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Return) { vm.TransparencyInput = transparencyBox.Text ?? ""; transparencyBox.Text = vm.TransparencyInput; transparencyBox.SelectAll(); e.Handled = true; }
            else if (e.Key == Key.Up) { vm.TransparencyInput = (vm.Transparency + 1).ToString(System.Globalization.CultureInfo.InvariantCulture); e.Handled = true; }
            else if (e.Key == Key.Down) { vm.TransparencyInput = (vm.Transparency - 1).ToString(System.Globalization.CultureInfo.InvariantCulture); e.Handled = true; }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        // After leaving the box, show the real value (clamped, or the old one when the text was not a number).
        transparencyBox.LostFocus += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => transparencyBox.Text = vm.TransparencyInput);
        var transparencyPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 0) };
        transparencyPanel.Children.Add(transparencyBox);
        // V36 item 17: the % sign gets the Pen > Manual Pressure look and gap.
        transparencyPanel.Children.Add(new TextBlock { Text = "%", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 6, 0, 0) });
        Put(transparencyPanel, 4, 1);
        var reset = new Button { Content = vm.ResetLabel, Command = vm.ResetCommand, Padding = new Thickness(12, 6), HorizontalAlignment = HorizontalAlignment.Left };
        Put(reset, 5); Grid.SetRowSpan(reset, 2); reset.VerticalAlignment = VerticalAlignment.Center;
        var save = new Button { Content = vm.SaveLabel, Command = vm.SaveCommand, Padding = new Thickness(22, 8), Margin = new Thickness(0, 0, 8, 0) };
        if (Application.Current?.TryFindResource("AccentButton", out var accent) == true && accent is Avalonia.Styling.ControlTheme t) save.Theme = t;
        Put(save, 6); Grid.SetRowSpan(save, 2); save.VerticalAlignment = VerticalAlignment.Center;
        var cancel = new Button { Content = vm.CancelLabel, Command = vm.CancelCommand, Padding = new Thickness(16, 8), VerticalAlignment = VerticalAlignment.Center };
        Put(cancel, 7); Grid.SetRowSpan(cancel, 2);
        var footerWrap = new StackPanel();
        footerWrap.Children.Add(new Border { Height = 1, Margin = new Thickness(0, 16, 0, 0), [!Border.BackgroundProperty] = new DynamicResourceExtension("DividerBrush") });
        footerWrap.Children.Add(footer);
        DockPanel.SetDock(footerWrap, Dock.Bottom);

        var root = new DockPanel { Margin = new Thickness(24) };
        root.Children.Add(heading);
        root.Children.Add(footerWrap);
        var area = new ScrollViewer
        {
            Name = AreaName, Content = body,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };
        // A ScrollViewer measures its content without a limit, so the ring's column is given the area's size by hand: as big as the
        // free space (the ring then scales to it), but not smaller than the ring's minimum (then the area scrolls). The settings
        // column keeps its own height; when it is taller than the area, that is what scrolls.
        void Fit()
        {
            double rightW = right.Margin.Left + Math.Max(right.MinWidth, right.Bounds.Width);
            double chrome = where.Bounds.Height + (back.IsVisible ? back.Bounds.Height + left.RowSpacing : 0) + left.RowSpacing;
            left.Height = Math.Max(MinPieDiameter + chrome, area.Bounds.Height);
            // 20 px stay free for the vertical scrollbar, so a scrollbar never makes the other one appear (and eat the ring's room).
            left.Width = Math.Max(MinPieDiameter, area.Bounds.Width - rightW - 20);
        }
        area.SizeChanged += (_, _) => Fit();
        where.SizeChanged += (_, _) => Fit();
        back.SizeChanged += (_, _) => Fit();
        right.SizeChanged += (_, _) => Fit();
        root.Children.Add(area);
        return root;
    }
}

/// <summary>TASKS #60: holds the ring. It gets the free space, draws the ring at <see cref="Preferred"/> (the menu size) when that
/// fits, else as big as fits, never under <see cref="MinDiameter"/> (the caller's area scrolls then). The ring stays centred.</summary>
internal sealed class PieFit : Decorator
{
    public static readonly StyledProperty<double> PreferredProperty = AvaloniaProperty.Register<PieFit, double>(nameof(Preferred), 460);
    public double Preferred { get => GetValue(PreferredProperty); set => SetValue(PreferredProperty, value); }
    public double MinDiameter { get; set; } = 260;

    static PieFit() { AffectsMeasure<PieFit>(PreferredProperty); AffectsArrange<PieFit>(PreferredProperty); }

    private double Diameter(Size available)
    {
        double free = Math.Min(double.IsInfinity(available.Width) ? double.PositiveInfinity : available.Width,
                               double.IsInfinity(available.Height) ? double.PositiveInfinity : available.Height);
        return Math.Max(1, Math.Min(Preferred, Math.Max(MinDiameter, free)));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double d = Diameter(availableSize);
        Child?.Measure(new Size(d, d));
        // Take the whole free height (and width) so the ring does not move while the size slider does.
        double w = double.IsInfinity(availableSize.Width) ? Math.Max(d, Preferred) : Math.Max(availableSize.Width, d);
        double h = double.IsInfinity(availableSize.Height) ? Math.Max(d, Preferred) : Math.Max(availableSize.Height, d);
        return new Size(w, h);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double d = Diameter(finalSize);
        Child?.Arrange(new Rect((finalSize.Width - d) / 2, (finalSize.Height - d) / 2, d, d));
        return finalSize;
    }
}
