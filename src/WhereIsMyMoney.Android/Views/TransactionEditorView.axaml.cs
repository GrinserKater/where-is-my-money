using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using WhereIsMyMoney.ViewModels;

namespace WhereIsMyMoney.Android.Views;

public partial class TransactionEditorView : UserControl
{
    private TransactionEditorViewModel? _editor;

    public TransactionEditorView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;

        // a tag that is picked or typed is added at once
        TagsBox.Picked    += (_, _) => _editor?.TagsField.Commit();
        TagsBox.Submitted += (_, _) => _editor?.TagsField.Commit();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_editor is not null)
            _editor.PropertyChanged -= OnEditorPropertyChanged;
        _editor = DataContext as TransactionEditorViewModel;
        if (_editor is not null)
            _editor.PropertyChanged += OnEditorPropertyChanged;
        ShowDetails(_editor is { IsLoaded: true } && HasDetails(_editor));
    }

    /// <summary>When the form has read what it offers, the details of an edited transaction that has some are shown.</summary>
    private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TransactionEditorViewModel.IsLoaded) && _editor is { IsLoaded: true } && HasDetails(_editor))
            ShowDetails(true);
    }

    private static bool HasDetails(TransactionEditorViewModel editor) =>
        editor.IsEditMode
        && (!string.IsNullOrWhiteSpace(editor.Description) || !string.IsNullOrWhiteSpace(editor.Note)
            || editor.CategoryField.HasInput || editor.CounterpartyField.HasInput || editor.TagsField.Chips.Count > 0);

    /// <summary>A tap outside the question before a deletion closes it.</summary>
    private void OnScrimPressed(object? sender, PointerPressedEventArgs e) => _editor?.TryGoBack();

    private void OnMoreClick(object? sender, RoutedEventArgs e) => ShowDetails(!DetailsPanel.IsVisible);

    private void ShowDetails(bool shown)
    {
        DetailsPanel.IsVisible = shown;
        MoreButton.Content     = shown ? "▴ Fewer details" : "▾ More details";
    }
}
