using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Views;

public partial class ArchivableRowView : UserControl
{
    public static readonly StyledProperty<object?> EditExtrasProperty =
        AvaloniaProperty.Register<ArchivableRowView, object?>(nameof(EditExtras));

    /// <summary>Extra controls shown in the edit row, between the name box and the confirm button.</summary>
    public object? EditExtras
    {
        get => GetValue(EditExtrasProperty);
        set => SetValue(EditExtrasProperty, value);
    }

    private INotifyPropertyChanged? _observed;

    public ArchivableRowView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_observed is not null)
            _observed.PropertyChanged -= OnRowPropertyChanged;

        _observed = DataContext as INotifyPropertyChanged;

        if (_observed is not null)
            _observed.PropertyChanged += OnRowPropertyChanged;
    }

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ArchivableRowViewModel.IsEditing)
            && sender is ArchivableRowViewModel { IsEditing: true })
            Dispatcher.UIThread.Post(FocusEditNameBox);
    }

    /// <summary>Puts the caret at the end of the name, with nothing selected, so the user can type right away.</summary>
    private void FocusEditNameBox()
    {
        EditNameBox.Focus();
        var end = EditNameBox.Text?.Length ?? 0;
        EditNameBox.SelectionStart = end;
        EditNameBox.SelectionEnd   = end;
        EditNameBox.CaretIndex     = end;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == EditExtrasProperty)
            ExtrasPresenter.Content = change.NewValue;
    }

    private void EditNameBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not ArchivableRowViewModel row) return;

        if (e.Key == Key.Return)
        {
            row.ConfirmEditCommand?.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            row.CancelEditCommand?.Execute(null);
            e.Handled = true;
        }
    }
}
