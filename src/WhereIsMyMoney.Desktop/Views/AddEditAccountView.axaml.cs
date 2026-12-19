using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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
        {
            vm.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(AddEditAccountViewModel.IsEmojiInputVisible)
                    && vm.IsEmojiInputVisible)
                    EmojiTextBox.Focus();
            };
            vm.OnGroupTextResetRequested = text =>
                Dispatcher.UIThread.Post(() => GroupBox.Text = text);
        }
    }

    private Currency? _savedCurrency;
    private bool      _isOpeningDropdown;
    private TextBox?  _groupInnerTextBox;

    /// <summary>
    /// Entering the field empties the box, so that its list shows every currency at once. Picking an entry is no entering: since Avalonia 12.2
    /// the list takes the focus when the user picks an entry and gives it back to the box when the entry is taken, and both moves raise
    /// this event. Emptying the box then lost the choice and opened the list again (#102).
    /// </summary>
    private void CurrencyBox_GotFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not AutoCompleteBox acb || DataContext is not AddEditAccountViewModel vm)
            return;

        if (IsInsideDropDown(acb, e.Source) || (e is FocusChangedEventArgs focus && IsInsideDropDown(acb, focus.OldFocusedElement)))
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

    /// <summary>Whether the element is in the drop-down list of the box, which is a popup of its own.</summary>
    private static bool IsInsideDropDown(AutoCompleteBox box, object? element) =>
        element is Visual visual
        && box.GetVisualDescendants().OfType<Popup>().FirstOrDefault()?.Child is { } content
        && content.IsVisualAncestorOf(visual);

    private void CurrencyBox_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (DataContext is AddEditAccountViewModel vm && vm.SelectedCurrency is null && _savedCurrency is not null)
            vm.SelectedCurrency = _savedCurrency;
        _savedCurrency = null;
    }

    private void GroupBox_GotFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not AutoCompleteBox acb)
            return;

        Dispatcher.UIThread.Post(() =>
        {
            _groupInnerTextBox = acb.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
            if (_groupInnerTextBox is null) return;

            _groupInnerTextBox.TextChanged += GroupInnerTextBox_TextChanged;

            if (!string.IsNullOrEmpty(acb.Text))
            {
                _groupInnerTextBox.SelectAll();
                acb.IsDropDownOpen = true;
            }
            else
            {
                _isOpeningDropdown = true;
                _groupInnerTextBox.Text = " ";
                Dispatcher.UIThread.Post(() =>
                {
                    _groupInnerTextBox.Text = string.Empty;
                    _isOpeningDropdown = false;
                });
            }
        });
    }

    private void GroupBox_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (_groupInnerTextBox is not null)
        {
            _groupInnerTextBox.TextChanged -= GroupInnerTextBox_TextChanged;
            _groupInnerTextBox = null;
        }

        if (sender is not AutoCompleteBox acb || DataContext is not AddEditAccountViewModel vm)
            return;

        if (vm.SelectedGroup is null)
            vm.GroupNameInput = acb.Text?.Trim() ?? string.Empty;
    }

    private void GroupInnerTextBox_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isOpeningDropdown) return;
        if (DataContext is not AddEditAccountViewModel vm) return;
        if (sender is not TextBox tb) return;

        vm.GroupNameInput = tb.Text?.Trim() ?? string.Empty;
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
