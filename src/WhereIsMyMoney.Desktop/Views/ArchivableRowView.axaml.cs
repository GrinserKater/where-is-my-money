using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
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

    public ArchivableRowView()
    {
        InitializeComponent();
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
