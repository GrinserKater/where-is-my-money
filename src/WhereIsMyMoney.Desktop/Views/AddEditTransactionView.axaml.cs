using System.ComponentModel;
using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Views;

public partial class AddEditTransactionView : UserControl
{
    // Avalonia: zmiana SelectedIndex w edytowalnym ComboBox synchronicznie nadpisuje Text nazwą itemu
    // (UpdateInputTextFromSelection), co przycina kursor i psuje tekst wpisany przez użytkownika.
    // Przy włączonym prywatnym polu _skipNextTextChanged ta aktualizacja jest pomijana, więc podczas
    // nawigacji strzałkami ustawiamy je na true wokół zmiany SelectedIndex.
    // Ryzyko: pole jest prywatne — jeśli Avalonia zmieni jego nazwę, reflection zwróci null,
    // a nawigacja strzałkami znowu będzie zmieniać tekst w polu i przesuwać kursor.
    // Naprawa: odczytać nową nazwę pola ze źródeł Avalonii
    // (GitHub: src/Avalonia.Controls/ComboBox.cs) i zaktualizować string poniżej.
    private static readonly FieldInfo? SkipNextTextChangedField =
        typeof(ComboBox).GetField("_skipNextTextChanged", BindingFlags.NonPublic | BindingFlags.Instance);

    private Currency?                    _savedCurrency;
    private AddEditTransactionViewModel? _vm;
    private string?                      _navigationSavedText;
    private bool                         _suppressDropDownOpen;
    private TextBox?                     _categoryInputTextBox;

    public AddEditTransactionView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        CategoryBox.DropDownOpened  += OnCategoryDropDownOpened;
        CategoryBox.DropDownClosed  += OnCategoryDropDownClosed;
        CategoryBox.PropertyChanged += OnCategoryBoxPropertyChanged;
        CategoryBox.TemplateApplied += OnCategoryBoxTemplateApplied;
        this.AddHandler(InputElement.KeyDownEvent, CategoryBox_KeyDown, RoutingStrategies.Tunnel);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_vm is not null)
        {
            _vm.PropertyChanged        -= OnVmPropertyChanged;
            _vm.DropDownCloseRequested -= OnDropDownCloseRequested;
        }

        _vm = DataContext as AddEditTransactionViewModel;

        if (_vm is not null)
        {
            TransactionDatePicker.SelectedDate  = _vm.SelectedDate;
            _vm.PropertyChanged                += OnVmPropertyChanged;
            _vm.DropDownCloseRequested         += OnDropDownCloseRequested;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AddEditTransactionViewModel.SelectedDate))
            TransactionDatePicker.SelectedDate = _vm?.SelectedDate;

        if (e.PropertyName == nameof(AddEditTransactionViewModel.CategoryText)
            && _vm is not null
            && !CategoryBox.IsDropDownOpen
            && !_suppressDropDownOpen
            && !string.IsNullOrEmpty(_vm.CategoryText)
            && _vm.HasCategoryMatches(_vm.CategoryText)
            && (_vm.SelectedCategory is null
                || !string.Equals(_vm.CategoryText, _vm.SelectedCategory.Name, StringComparison.Ordinal)))
            CategoryBox.IsDropDownOpen = true;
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

    private void CategoryBox_DropDownOpened(object? sender, EventArgs e)
    {
        if (DataContext is not AddEditTransactionViewModel vm) return;
        if (!string.IsNullOrEmpty(vm.CategoryText)
            && (vm.SelectedCategory is null
                || !string.Equals(vm.CategoryText, vm.SelectedCategory.Name, StringComparison.Ordinal)))
            return;
        vm.FilterCategories(string.Empty);
    }

    private void OnCategoryDropDownOpened(object? sender, EventArgs e)
    {
        if (_vm is not null) _vm.IsCategoryDropDownOpen = true;
    }

    private void OnCategoryDropDownClosed(object? sender, EventArgs e)
    {
        var vm        = _vm;
        var savedText = _navigationSavedText;
        _navigationSavedText = null;

        // ComboBox po zamknięciu popupu robi Focus() + SelectAll() i dopiero potem zgłasza to zdarzenie.
        Dispatcher.UIThread.Post(() =>
        {
            if (_categoryInputTextBox is not { } tb) return;
            var len = tb.Text?.Length ?? 0;
            tb.SelectionStart = len;
            tb.SelectionEnd   = len;
        });

        if (vm is null) return;

        Dispatcher.UIThread.Post(() =>
        {
            vm.IsCategoryDropDownOpen = false;

            if (savedText is not null)
            {
                _suppressDropDownOpen  = true;
                vm.IsNavigatingByKeyboard = true;
                vm.CategoryText           = savedText;
                vm.IsNavigatingByKeyboard = false;
                Dispatcher.UIThread.Post(() => _suppressDropDownOpen = false);
            }
        });
    }

    private void OnDropDownCloseRequested(object? sender, EventArgs e)
        => CategoryBox.IsDropDownOpen = false;

    private void OnCategoryBoxTemplateApplied(object? sender, TemplateAppliedEventArgs e)
    {
        if (e.NameScope.Find<Popup>("PART_Popup") is { } popup)
            popup.OverlayDismissEventPassThrough = true;

        if (_categoryInputTextBox is not null)
            _categoryInputTextBox.GotFocus -= OnCategoryInputGotFocus;
        _categoryInputTextBox = e.NameScope.Find<TextBox>("PART_EditableTextBox")
                                ?? CategoryBox.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
        if (_categoryInputTextBox is not null)
            _categoryInputTextBox.GotFocus += OnCategoryInputGotFocus;
    }

    private void OnCategoryInputGotFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox tb) return;
        var len = tb.Text?.Length ?? 0;
        tb.SelectionStart = len;
        tb.SelectionEnd   = len;
        Dispatcher.UIThread.Post(() =>
        {
            len = tb.Text?.Length ?? 0;
            tb.SelectionStart = len;
            tb.SelectionEnd   = len;
        });
    }

    private void OnCategoryBoxPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != ComboBox.TextProperty) return;
        if (_vm is null || _vm.IsNavigatingByKeyboard) return;
        var text = e.NewValue as string ?? string.Empty;
        if (!string.Equals(text, _vm.CategoryText, StringComparison.Ordinal))
            _vm.CategoryText = text;
    }

    private void CategoryBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (!CategoryBox.IsKeyboardFocusWithin) return;

        if (!CategoryBox.IsDropDownOpen)
        {
            if (e.Key is Key.Down or Key.Up)
            {
                if (_vm is not null && _navigationSavedText is null)
                    _navigationSavedText = _vm.CategoryText;
                CategoryBox.IsDropDownOpen = true;
                e.Handled = true;
            }
            return;
        }

        switch (e.Key)
        {
            case Key.Down:
            {
                if (_vm is null) { e.Handled = true; break; }
                if (_navigationSavedText is null) _navigationSavedText = _vm.CategoryText;
                var next = CategoryBox.SelectedIndex < 0 ? 0 : CategoryBox.SelectedIndex + 1;
                _vm.IsNavigatingByKeyboard = true;
                SkipNextTextChangedField?.SetValue(CategoryBox, true);
                try { if (next < CategoryBox.ItemCount) CategoryBox.SelectedIndex = next; }
                finally { SkipNextTextChangedField?.SetValue(CategoryBox, false); }
                _vm.IsNavigatingByKeyboard = false;
                e.Handled = true;
                break;
            }
            case Key.Up:
            {
                if (_vm is null) { e.Handled = true; break; }
                if (_navigationSavedText is null) _navigationSavedText = _vm.CategoryText;
                _vm.IsNavigatingByKeyboard = true;
                SkipNextTextChangedField?.SetValue(CategoryBox, true);
                try { if (CategoryBox.SelectedIndex > 0) CategoryBox.SelectedIndex--; }
                finally { SkipNextTextChangedField?.SetValue(CategoryBox, false); }
                _vm.IsNavigatingByKeyboard = false;
                e.Handled = true;
                break;
            }
            case Key.Return:
            {
                _navigationSavedText = null;
                if (CategoryBox.SelectedItem is CategoryPickerItem selected && _vm is not null)
                {
                    _vm.IsNavigatingByKeyboard = true;
                    _vm.CategoryText           = selected.Name;
                    _vm.IsNavigatingByKeyboard = false;
                }
                CategoryBox.IsDropDownOpen = false;
                e.Handled = true;
                break;
            }
        }
    }

}
