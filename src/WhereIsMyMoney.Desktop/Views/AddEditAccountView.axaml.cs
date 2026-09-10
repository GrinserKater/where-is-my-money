using Avalonia.Controls;
using Avalonia.Input;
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
