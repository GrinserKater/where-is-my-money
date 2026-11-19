using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using WhereIsMyMoney.Desktop.Controls;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Views;

/// <summary>
/// A labelled <see cref="SuggestComboBox"/> with a clear button and an "archived" hint, bound to an
/// <see cref="ISuggestionFieldViewModel"/>. The field view model is set through <see cref="Field"/> (not the
/// data context) so that <see cref="Label"/> and <see cref="HintText"/> can be bound to the surrounding view model.
/// </summary>
public partial class SuggestionField : UserControl
{
    public static readonly StyledProperty<ISuggestionFieldViewModel?> FieldProperty =
        AvaloniaProperty.Register<SuggestionField, ISuggestionFieldViewModel?>(nameof(Field));

    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<SuggestionField, string?>(nameof(Label));

    public static readonly StyledProperty<string?> HintTextProperty =
        AvaloniaProperty.Register<SuggestionField, string?>(nameof(HintText));

    public static readonly StyledProperty<IDataTemplate?> ItemTemplateProperty =
        AvaloniaProperty.Register<SuggestionField, IDataTemplate?>(nameof(ItemTemplate));

    /// <summary>The field state shown by this control.</summary>
    public ISuggestionFieldViewModel? Field
    {
        get => GetValue(FieldProperty);
        set => SetValue(FieldProperty, value);
    }

    /// <summary>Caption above the box, e.g. "CATEGORY".</summary>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <summary>Text shown under the box while it names an archived entry.</summary>
    public string? HintText
    {
        get => GetValue(HintTextProperty);
        set => SetValue(HintTextProperty, value);
    }

    /// <summary>How a suggestion is drawn.</summary>
    public IDataTemplate? ItemTemplate
    {
        get => GetValue(ItemTemplateProperty);
        set => SetValue(ItemTemplateProperty, value);
    }

    /// <summary>The editable box, for tests and focus handling.</summary>
    public SuggestComboBox ComboBox => Box;

    public SuggestionField()
    {
        InitializeComponent();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == FieldProperty)
            FieldRoot.DataContext = change.NewValue;
        else if (change.Property == LabelProperty)
            LabelBlock.Text = change.NewValue as string;
        else if (change.Property == HintTextProperty)
            HintBlock.Text = change.NewValue as string;
        else if (change.Property == ItemTemplateProperty)
            Box.ItemTemplate = change.NewValue as IDataTemplate;
    }
}
