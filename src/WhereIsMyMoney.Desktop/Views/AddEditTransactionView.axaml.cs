using System.ComponentModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Views;

public partial class AddEditTransactionView : UserControl
{
    private Currency?                    _savedCurrency;
    private AddEditTransactionViewModel? _vm;

    public AddEditTransactionView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_vm is not null)
            _vm.PropertyChanged -= OnVmPropertyChanged;

        _vm = DataContext as AddEditTransactionViewModel;

        if (_vm is not null)
        {
            TransactionDatePicker.SelectedDate  = _vm.SelectedDate;
            _vm.PropertyChanged                += OnVmPropertyChanged;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AddEditTransactionViewModel.SelectedDate))
            TransactionDatePicker.SelectedDate = _vm?.SelectedDate;
    }

    private void TransactionDatePicker_OnSelectedDateChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_vm is not null)
            _vm.SelectedDate = TransactionDatePicker.SelectedDate;
    }

    private void CurrencyBox_GotFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not AutoCompleteBox acb || DataContext is not AddEditTransactionViewModel vm)
            return;

        _savedCurrency = vm.SelectedCurrency;

        Dispatcher.UIThread.Post(() =>
        {
            var innerTextBox = acb.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
            if (innerTextBox is null) return;
            innerTextBox.Text = " ";
            Dispatcher.UIThread.Post(() => innerTextBox.Text = string.Empty);
        });
    }

    private void CurrencyBox_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (DataContext is AddEditTransactionViewModel vm && vm.SelectedCurrency is null && _savedCurrency is not null)
            vm.SelectedCurrency = _savedCurrency;
        _savedCurrency = null;
    }
}
