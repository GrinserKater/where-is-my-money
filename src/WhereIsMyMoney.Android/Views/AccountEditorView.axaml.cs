using System;
using System.ComponentModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using WhereIsMyMoney.ViewModels;

namespace WhereIsMyMoney.Android.Views;

public partial class AccountEditorView : UserControl
{
    private AccountEditorViewModel? _editor;

    public AccountEditorView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded             += (_, _) => ShowChoices();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_editor is not null)
            _editor.PropertyChanged -= OnEditorPropertyChanged;
        _editor = DataContext as AccountEditorViewModel;
        if (_editor is not null)
            _editor.PropertyChanged += OnEditorPropertyChanged;
        ShowChoices();
    }

    private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AccountEditorViewModel.Icon) or nameof(AccountEditorViewModel.IsEmojiIconSelected)
            or nameof(AccountEditorViewModel.Color) or nameof(AccountEditorViewModel.IsLoaded))
            ShowChoices();
    }

    /// <summary>A colour is chosen, and chosen again to take it off.</summary>
    private void OnSwatchClick(object? sender, RoutedEventArgs e)
    {
        if (_editor is null || (sender as Control)?.Tag is not string color)
            return;

        _editor.Color = _editor.Color == color ? null : color;
    }

    /// <summary>Rings the icon and the colour that are chosen.</summary>
    private void ShowChoices()
    {
        if (_editor is null)
            return;

        foreach (var chip in IconPanel.Children.OfType<Button>())
        {
            var chosen = chip.Tag as string == "emoji" ? _editor.IsEmojiIconSelected : chip.Tag as string == _editor.Icon;
            chip.Classes.Set("on", chosen);
        }

        foreach (var swatch in SwatchList.GetVisualDescendants().OfType<Button>())
            swatch.Classes.Set("on", swatch.Tag as string == _editor.Color && _editor.Color is not null);
    }
}
