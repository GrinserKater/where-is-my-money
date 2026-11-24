using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using WhereIsMyMoney.Desktop.Search;

namespace WhereIsMyMoney.Desktop.Controls;

/// <summary>
/// A text made of <see cref="TextPart"/>s: dimmed pieces are drawn in a dimmed colour and the pieces the user searched
/// for get a yellow background, like the matches of a browser's search.
/// </summary>
public class HighlightedTextBlock : TextBlock
{
    public static readonly StyledProperty<IReadOnlyList<TextPart>?> PartsProperty =
        AvaloniaProperty.Register<HighlightedTextBlock, IReadOnlyList<TextPart>?>(nameof(Parts));

    public static readonly IBrush MatchBackground = new SolidColorBrush(Color.Parse("#FFD54F"));
    public static readonly IBrush MatchForeground = new SolidColorBrush(Color.Parse("#141417"));
    public static readonly IBrush DimmedForeground = new SolidColorBrush(Color.Parse("#7A7A90"));

    static HighlightedTextBlock()
    {
        PartsProperty.Changed.AddClassHandler<HighlightedTextBlock>((block, _) => block.Rebuild());
    }

    public IReadOnlyList<TextPart>? Parts
    {
        get => GetValue(PartsProperty);
        set => SetValue(PartsProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    private void Rebuild()
    {
        Inlines ??= new InlineCollection();
        Inlines.Clear();

        foreach (var part in Parts ?? [])
        {
            var run = new Run(part.Text);
            if (part.IsMatch)
            {
                run.Background = MatchBackground;
                run.Foreground = MatchForeground;
            }
            else if (part.IsDimmed)
            {
                run.Foreground = DimmedForeground;
            }
            Inlines.Add(run);
        }
    }
}
