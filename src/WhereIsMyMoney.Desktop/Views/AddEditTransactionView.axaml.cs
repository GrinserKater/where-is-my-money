using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Views;

public partial class AddEditTransactionView : UserControl
{
    private Currency? _savedCurrency;

    public AddEditTransactionView()
    {
        InitializeComponent();
        // Tunnelling: the box handles the keys itself (the Down arrow opens its list, filtered by the text it holds).
        CurrencyBox.AddHandler(InputElement.KeyDownEvent, CurrencyBox_KeyDown, RoutingStrategies.Tunnel);
        CurrencyBox.AddHandler(InputElement.TextInputEvent, CurrencyBox_TextInput, RoutingStrategies.Tunnel);
        CurrencyBox.TemplateApplied += CurrencyBox_TemplateApplied;
    }

    /// <summary>
    /// A control character is no part of a currency. The box passes the focus to its text box by itself, as the date picker does, so on
    /// macOS the text input with the Tab character that follows the Tab key reaches that text box and replaces the selected currency (#75).
    /// </summary>
    private static void CurrencyBox_TextInput(object? sender, TextInputEventArgs e)
    {
        if (e.Text is { } text && text.Any(char.IsControl))
            e.Handled = true;
    }

    /// <summary>The Down arrow opens the list with every currency, not only with the one that the text names: the list is not filtered until the text changes.</summary>
    private void CurrencyBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Down || CurrencyBox.IsDropDownOpen)
            return;

        CurrencyBox.FilterMode     = AutoCompleteFilterMode.None;
        CurrencyBox.IsDropDownOpen = true;
        e.Handled = true;
    }

    /// <summary>Any change of the text (typing, Backspace, paste, cut) makes the list show again only the currencies that hold it.</summary>
    private void CurrencyBox_TemplateApplied(object? sender, TemplateAppliedEventArgs e)
    {
        if (e.NameScope.Find<TextBox>("PART_TextBox") is { } box)
            box.PropertyChanged += (_, args) =>
            {
                if (args.Property == TextBox.TextProperty)
                    ShowOnlyMatching();
            };
    }

    /// <summary>The list shows the currencies that hold the text (the usual filter of the box).</summary>
    private void ShowOnlyMatching() => CurrencyBox.FilterMode = AutoCompleteFilterMode.Contains;

    /// <summary>
    /// The currency stays shown (the box selects it itself when it gets the focus, so the first typed character replaces it) and the
    /// list does not open until the user types or presses the Down arrow. The box used to empty its text here, which the box takes for
    /// typing: the currency seemed to vanish and the list opened at once (#75). The currency is remembered, to be put back when
    /// the user leaves the box with text that is no currency.
    /// </summary>
    private void CurrencyBox_GotFocus(object? sender, RoutedEventArgs e)
    {
        if (DataContext is AddEditTransactionViewModel vm)
            _savedCurrency = vm.SelectedCurrency;
    }

    private void CurrencyBox_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (DataContext is AddEditTransactionViewModel vm && vm.SelectedCurrency is null && _savedCurrency is not null)
            vm.SelectedCurrency = _savedCurrency;
        _savedCurrency = null;
    }

    /// <summary>A rate box that is left with a text that is no rate shows the last valid rate again (#79).</summary>
    private void RateBox_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (DataContext is AddEditTransactionViewModel vm)
            vm.CommitExchangeRateText();
    }
}
