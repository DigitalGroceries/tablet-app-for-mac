using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenTabletArtist.Services;

namespace OpenTabletArtist.ViewModels;

public partial class TabletDetailViewModel
{
    // ── V35 #342b (Digital Groceries' own mockup, 17 Dec 2026, OK 10:16 UTC): one card for the chosen pen button ───────────────
    // The button is chosen by clicking its number on the pen picture or by pressing the real button on the pen (Digital Groceries: "Both").
    // Its number is lit green. Button 3 shows only on pens that have one.

    /// <summary>The chosen pen button (1-based).</summary>
    [ObservableProperty] private int _selectedPenButton = 1;
    /// <summary>The chosen button's row: the Pen page shows its one card.</summary>
    [ObservableProperty] private PenSwitchRowViewModel? _selectedPenRow;

    public bool IsPenButton1Selected => SelectedPenButton == 1 && PenButton1Row != null;
    public bool IsPenButton2Selected => SelectedPenButton == 2 && PenButton2Row != null;
    public bool IsPenButton3Selected => SelectedPenButton == 3 && PenButton3Row != null;

    partial void OnSelectedPenButtonChanged(int value) => RefreshSelectedPenRow();
    partial void OnPenButton1RowChanged(PenSwitchRowViewModel? value) => RefreshSelectedPenRow();
    partial void OnPenButton2RowChanged(PenSwitchRowViewModel? value) => RefreshSelectedPenRow();
    partial void OnPenButton3RowChanged(PenSwitchRowViewModel? value) => RefreshSelectedPenRow();

    /// <summary>Clicking a number on the pen picture.</summary>
    [RelayCommand]
    public void SelectPenButton(int number)
    {
        if (RowFor(number) == null) return;
        if (number != SelectedPenButton) AppLog.Info($"Pen page: pen button {number} chosen (clicked on the pen picture).");
        SelectedPenButton = number;
    }

    private PenSwitchRowViewModel? RowFor(int number) => number switch
    {
        1 => PenButton1Row,
        2 => PenButton2Row,
        3 => PenButton3Row,
        _ => null,
    };

    /// <summary>Keeps the choice when the rows are rebuilt (a pen with fewer buttons falls back to button 1).</summary>
    private void RefreshSelectedPenRow()
    {
        if (RowFor(SelectedPenButton) == null && SelectedPenButton != 1 && PenButton1Row != null)
        {
            SelectedPenButton = 1;   // calls back here
            return;
        }
        SelectedPenRow = RowFor(SelectedPenButton);
        OnPropertyChanged(nameof(IsPenButton1Selected));
        OnPropertyChanged(nameof(IsPenButton2Selected));
        OnPropertyChanged(nameof(IsPenButton3Selected));
    }

    /// <summary>Pressing the real button on the pen chooses it (the first one pressed, when several go down together).</summary>
    private void SelectPressedPenButton(bool b1, bool b2, bool b3, bool was1, bool was2, bool was3)
    {
        int n = b1 && !was1 ? 1 : b2 && !was2 ? 2 : b3 && !was3 ? 3 : 0;
        if (n == 0 || n == SelectedPenButton || RowFor(n) == null) return;
        AppLog.Info($"Pen page: pen button {n} chosen (pressed on the pen).");
        SelectedPenButton = n;
    }
}
