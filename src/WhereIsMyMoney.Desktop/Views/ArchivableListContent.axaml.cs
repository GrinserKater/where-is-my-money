using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Threading;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Views;

public partial class ArchivableListContent : UserControl
{
    public static readonly StyledProperty<IDataTemplate?> RowTemplateProperty =
        AvaloniaProperty.Register<ArchivableListContent, IDataTemplate?>(nameof(RowTemplate));

    public static readonly StyledProperty<object?> AddFormExtrasProperty =
        AvaloniaProperty.Register<ArchivableListContent, object?>(nameof(AddFormExtras));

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

    private static readonly IDataTemplate DefaultRowTemplate = new FuncDataTemplate<ArchivableRowViewModel>(
        (_, _) => new ArchivableRowView { Margin = new Thickness(0, 6, 0, 2) });

    private INotifyPropertyChanged? _observed;

    public ArchivableListContent()
    {
        InitializeComponent();
        RowsList.ItemTemplate = DefaultRowTemplate;
        DataContextChanged += OnDataContextChanged;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == RowTemplateProperty)
            RowsList.ItemTemplate = change.NewValue as IDataTemplate ?? DefaultRowTemplate;
        else if (change.Property == AddFormExtrasProperty)
        {
            AddExtrasPresenter.Content = change.NewValue;
            AddFormGrid.ColumnDefinitions = ColumnDefinitions.Parse(change.NewValue is null ? "*" : "*,*");
        }
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_observed is not null)
            _observed.PropertyChanged -= OnViewModelPropertyChanged;

        _observed = DataContext as INotifyPropertyChanged;

        if (_observed is not null)
            _observed.PropertyChanged += OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(IArchivableListViewModel.IsAdding)
            && sender is IArchivableListViewModel { IsAdding: true })
            Dispatcher.UIThread.Post(() => NewNameBox.Focus());
    }

    private void NewNameBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not IArchivableListViewModel vm) return;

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
