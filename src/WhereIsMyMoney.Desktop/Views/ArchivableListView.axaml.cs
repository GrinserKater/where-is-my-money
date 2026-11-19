using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace WhereIsMyMoney.Desktop.Views;

/// <summary>A management screen card: title, close button and an <see cref="ArchivableListContent"/>.</summary>
public partial class ArchivableListView : UserControl
{
    public static readonly StyledProperty<IDataTemplate?> RowTemplateProperty =
        AvaloniaProperty.Register<ArchivableListView, IDataTemplate?>(nameof(RowTemplate));

    public static readonly StyledProperty<object?> AddFormExtrasProperty =
        AvaloniaProperty.Register<ArchivableListView, object?>(nameof(AddFormExtras));

    /// <summary>How a row is drawn; defaults to a plain <see cref="ArchivableRowView"/>.</summary>
    public IDataTemplate? RowTemplate
    {
        get => GetValue(RowTemplateProperty);
        set => SetValue(RowTemplateProperty, value);
    }

    /// <summary>Extra fields shown next to the name in the add form (e.g. the category parent picker).</summary>
    public object? AddFormExtras
    {
        get => GetValue(AddFormExtrasProperty);
        set => SetValue(AddFormExtrasProperty, value);
    }

    public ArchivableListView()
    {
        InitializeComponent();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == RowTemplateProperty)
            ListContent.RowTemplate = change.NewValue as IDataTemplate;
        else if (change.Property == AddFormExtrasProperty)
            ListContent.AddFormExtras = change.NewValue;
    }
}
