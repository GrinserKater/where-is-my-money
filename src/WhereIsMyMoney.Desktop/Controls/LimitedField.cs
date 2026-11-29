using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.VisualTree;

namespace WhereIsMyMoney.Desktop.Controls;

/// <summary>
/// A text field with a limit on its length: the same behaviour for every such field of the app (#41). It wraps the field
/// (a <see cref="TextBox"/>, or a control that has one inside) and
/// <list type="bullet">
/// <item>limits the text box inside to <see cref="MaxLength"/>: the text cannot get longer, typing or pasting;</item>
/// <item>shows a message under the field as soon as the limit is reached, and for as long as the text is not shorter.</item>
/// </list>
/// A text that is already longer than the limit (stored before the limit was lowered) is shown in full, and the message says
/// how long it is. The limit itself comes from the model (for example <c>Transaction.MaxDescriptionLength</c>).
/// </summary>
public class LimitedField : ContentControl
{
    public static readonly StyledProperty<int> MaxLengthProperty =
        AvaloniaProperty.Register<LimitedField, int>(nameof(MaxLength));

    /// <summary>The message under the field; empty (and hidden) while the text is shorter than the limit.</summary>
    public static readonly StyledProperty<string?> MessageProperty =
        AvaloniaProperty.Register<LimitedField, string?>(nameof(Message));

    // A warning, not an error: the text is not wrong, it is only going to be cut.
    private static readonly IBrush MessageBrush = new ImmutableSolidColorBrush(Color.Parse("#FFB74D"));

    private TextBox? _box;

    public LimitedField()
    {
        // Built here (not in a style of the app), so the field looks and works the same wherever it is used.
        Template = new FuncControlTemplate<LimitedField>((owner, scope) =>
        {
            var presenter = new ContentPresenter { Name = "PART_ContentPresenter" };
            presenter.RegisterInNameScope(scope);
            presenter[!ContentPresenter.ContentProperty] = owner[!ContentProperty];

            var message = new TextBlock
            {
                Name         = "LimitMessage",
                FontSize     = 12,
                Foreground   = MessageBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin       = new Thickness(0, 5, 0, 0),
            };
            message.Bind(TextBlock.TextProperty, owner.GetObservable(MessageProperty));
            message.Bind(IsVisibleProperty, owner.GetObservable(MessageProperty, m => !string.IsNullOrEmpty(m)));

            return new StackPanel { Children = { presenter, message } };
        });
    }

    /// <summary>The longest text the field takes; 0 means no limit.</summary>
    public int MaxLength { get => GetValue(MaxLengthProperty); set => SetValue(MaxLengthProperty, value); }

    public string? Message { get => GetValue(MessageProperty); private set => SetValue(MessageProperty, value); }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LayoutUpdated += OnLayoutUpdated;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        LayoutUpdated -= OnLayoutUpdated;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ContentProperty)
        {
            Release();
            FindBox();
        }
        else if (change.Property == MaxLengthProperty)
        {
            Apply();
        }
    }

    /// <summary>
    /// A field made of a template (a combo box, a user control) has its text box only once the template has been applied,
    /// which is some time after the field was attached: the box is looked for after every layout pass until it is there.
    /// </summary>
    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        if (_box is null)
            FindBox();
    }

    private void FindBox()
    {
        var box = Content as TextBox ?? (Content as Visual)?.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
        if (box is null || ReferenceEquals(box, _box))
            return;

        Release();
        _box = box;
        _box.PropertyChanged += Box_PropertyChanged;
        Apply();
    }

    private void Release()
    {
        if (_box is not null)
            _box.PropertyChanged -= Box_PropertyChanged;
        _box = null;
        Message = null;
    }

    private void Box_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TextBox.TextProperty)
            ShowMessage();
    }

    private void Apply()
    {
        if (_box is null)
            return;

        _box.MaxLength = Math.Max(MaxLength, 0);
        ShowMessage();
    }

    private void ShowMessage()
    {
        var length = _box?.Text?.Length ?? 0;
        Message = _box is null || MaxLength <= 0 || length < MaxLength
            ? null
            : length == MaxLength
                ? $"Max {MaxLength} chars. Longer text will be cut."
                : $"Max {MaxLength} chars (now {length}). Longer text will be cut.";
    }
}
