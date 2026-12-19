using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Services;

namespace OpenTabletArtist.ViewModels;

/// <summary>One screen in the Mapping page's list (Digital Groceries 19 Dec 2026): a raised number button, lit while the pen uses that
/// screen; a click on the number or the name maps the tablet to it; a right-click on the name renames it.</summary>
public partial class DisplayRow : ObservableObject
{
    private readonly Action<int> _select;
    public DisplayInfo Display { get; }
    public int Number => Display.Number;
    public string Detail => Display.DetailSubLine;

    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private string _title;
    [ObservableProperty] private string _editText = "";

    public DisplayRow(DisplayInfo display, bool selected, Action<int> select)
    {
        Display = display; _select = select; _isSelected = selected;
        _title = DisplayNames.Title(display, DisplayNames.Custom(display));
    }

    [RelayCommand] private void Select() => _select(Number);

    public void BeginEdit()
    {
        EditText = DisplayNames.Custom(Display) ?? Display.DisplayTitle;
        IsEditing = true;
    }

    /// <summary>Return or leaving the box keeps the name; Escape puts the old one back.</summary>
    public void EndEdit(bool keep)
    {
        if (!IsEditing) return;
        IsEditing = false;
        if (!keep) return;
        DisplayNames.Set(Display, EditText);
        Title = DisplayNames.Title(Display, DisplayNames.Custom(Display));
    }
}
