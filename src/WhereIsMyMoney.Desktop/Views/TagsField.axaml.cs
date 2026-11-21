using Avalonia;
using Avalonia.Controls;
using WhereIsMyMoney.Desktop.Controls;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Views;

/// <summary>
/// The tags of a transaction as chips plus a suggestion box. The view model is set through <see cref="Field"/>
/// (not the data context) so the owner can bind it from its own view model.
/// </summary>
public partial class TagsField : UserControl
{
    public static readonly StyledProperty<TagsFieldViewModel?> FieldProperty =
        AvaloniaProperty.Register<TagsField, TagsFieldViewModel?>(nameof(Field));

    public TagsFieldViewModel? Field
    {
        get => GetValue(FieldProperty);
        set => SetValue(FieldProperty, value);
    }

    /// <summary>The editable box, for tests and focus handling.</summary>
    public SuggestComboBox ComboBox => InputField.ComboBox;

    public TagsField()
    {
        InitializeComponent();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == FieldProperty)
            FieldRoot.DataContext = change.NewValue;
    }
}
