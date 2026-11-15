using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Views;

public partial class CategoryManagementView : UserControl
{
    public CategoryManagementView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is CategoryManagementViewModel vm)
        {
            vm.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(CategoryManagementViewModel.IsAdding) && vm.IsAdding)
                    Dispatcher.UIThread.Post(() => NewNameBox.Focus());
            };
        }
    }

    private void EditNameBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox tb) return;
        var row = tb.DataContext as CategoryRowViewModel;
        if (row is null) return;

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

    private void NewNameBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not CategoryManagementViewModel vm) return;

        if (e.Key == Key.Return)
        {
            vm.ConfirmAddCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.CancelAddCommand.Execute(null);
            e.Handled = true;
        }
    }

}
