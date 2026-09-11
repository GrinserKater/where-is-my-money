using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Views;

public partial class AddEditAccountView : UserControl
{
    public AddEditAccountView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is AddEditAccountViewModel vm)
            vm.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(AddEditAccountViewModel.IsEmojiInputVisible)
                    && vm.IsEmojiInputVisible)
                    EmojiTextBox.Focus();
            };
    }

    private Currency? _savedCurrency;

    private void CurrencyBox_GotFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not AutoCompleteBox acb || DataContext is not AddEditAccountViewModel vm)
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
        if (DataContext is AddEditAccountViewModel vm && vm.SelectedCurrency is null && _savedCurrency is not null)
            vm.SelectedCurrency = _savedCurrency;
        _savedCurrency = null;
    }

    private void EmojiTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is AddEditAccountViewModel vm)
        {
            vm.ConfirmEmojiCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && DataContext is AddEditAccountViewModel vm2)
        {
            vm2.CancelEmojiInputCommand.Execute(null);
            e.Handled = true;
        }
    }
}
