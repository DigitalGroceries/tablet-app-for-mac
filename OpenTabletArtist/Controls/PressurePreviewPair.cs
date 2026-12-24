using System;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Helpers;
using OpenTabletArtist.Services;
using OpenTabletArtist.ViewModels;

namespace OpenTabletArtist.Controls;

/// <summary>
/// The two live drawings of the Pen page's Advanced Tip Feel (V36 item 57, the owner's mockup of 24 Dec 2026): "Raw Pressure" left
/// and "Processed Pressure" right, each with its live number, drawn from the driver's pen stream. The same drawing is stamped on
/// both; they differ only in pressure (raw, and after the curve and smoothing). One control (style guide 1b), the logic the old
/// Customise menu had (DynamicsView).
/// </summary>
public class PressurePreviewPair : Grid
{
    public PenTestCanvas Raw { get; } = new() { BrushMode = PenBrushMode.PressureToSize, IgnorePointer = true, FocusOnLoad = false };
    public PenTestCanvas Processed { get; } = new() { BrushMode = PenBrushMode.PressureToSize, IgnorePointer = true, FocusOnLoad = false };
    public TextBlock RawValue { get; } = new() { Text = "0" };
    public TextBlock ProcessedValue { get; } = new() { Text = "0" };
    private TabletDetailViewModel? _vm;

    public PressurePreviewPair()
    {
        ColumnDefinitions = new ColumnDefinitions("*,14,*");
        RowDefinitions = new RowDefinitions("Auto,*");
        Add(Header("Raw Pressure", RawValue), 0, 0);
        Add(Header("Processed Pressure", ProcessedValue), 0, 2);
        Add(Frame(Raw), 1, 0);
        Add(Frame(Processed), 1, 2);
        Raw.Cleared += Processed.Clear;
        Processed.Cleared += Raw.Clear;
        DataContextChanged += (_, _) =>
        {
            if (_vm != null) _vm.PreviewSample -= OnSample;
            _vm = DataContext as TabletDetailViewModel;
            if (_vm != null) _vm.PreviewSample += OnSample;
        };
        DetachedFromVisualTree += (_, _) => { if (_vm != null) _vm.PreviewSample -= OnSample; _vm = null; };
    }

    private void Add(Control c, int row, int col) { SetRow(c, row); SetColumn(c, col); Children.Add(c); }

    private static Control Header(string label, TextBlock value)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        g.Children.Add(new TextBlock { Text = label, FontWeight = FontWeight.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        var box = new Border { MinWidth = 56, MinHeight = 0, Padding = new Thickness(6, 2), Child = value };
        box.Classes.Add("penEndValue");
        SetColumn(box, 1); g.Children.Add(box);
        return g;
    }

    private static Control Frame(PenTestCanvas canvas) =>
        new Canvas { CornerRadius = new CornerRadius(0), Padding = new Thickness(0), ClipToBounds = true, Margin = new Thickness(0, 4, 0, 6), Content = canvas };

    public void Clear() { Raw.Clear(); Processed.Clear(); }

    /// <summary>Both drawings side by side as one image (item 58), 16 pt apart as on screen.</summary>
    public void Copy()
    {
        if (PenTestCanvas.SideBySide(Raw.Snapshot(), Processed.Snapshot(),
                OpenTabletArtist.Views.DynamicsView.GapPixels(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1)) is not { } snap) return;
        if (ClipboardImage.CopyBgra(snap.Bgra, snap.Width, snap.Height))
            ActionConfirmation.Show("confirm.image_copied", "Image copied");
        else
            ProfileToast.Show(ClipboardImage.FailureHint, "IconAlert");
    }

    /// <summary>Pressure as the 0-100 number the boxes show.</summary>
    public static string Number(double pressure) => Math.Round(Math.Clamp(pressure, 0, 1) * 100).ToString("0");

    private void OnSample(PenSample s, double processedPressure)
    {
        RawValue.Text = Number(s.Pressure);
        ProcessedValue.Text = Number(processedPressure);
        if (_vm?.MapRawToDesktop(s.RawX, s.RawY) is { } desktop
            && (TryLand(Raw, desktop, out var nx, out var ny) || TryLand(Processed, desktop, out nx, out ny)))
        {
            var p = s with { X = nx, Y = ny };
            Raw.AddSample(WithInk(p, p.Pressure));
            Processed.AddSample(WithInk(p, processedPressure));
            return;
        }
        Raw.EndStroke();
        Processed.EndStroke();
    }

    private static PenSample WithInk(PenSample s, double pressure) => s with { Pressure = pressure, IsDown = s.IsDown && pressure > 0 };

    private static bool TryLand(PenTestCanvas canvas, Vector2 desktop, out double nx, out double ny) =>
        PenSampleMapping.TryDesktopToCanvasNormalized(canvas, desktop, out nx, out ny) && nx >= 0 && nx <= 1 && ny >= 0 && ny <= 1;
}
