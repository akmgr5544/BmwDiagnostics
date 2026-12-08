using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Diag.App.Theme;

/// <summary>Draws a Lucide line icon (24 x 24 grid) from the <c>Icon.&lt;Key&gt;</c> geometry resource.</summary>
public sealed class Icon : Control
{
    private const double Grid = 24;
    private const double StrokeWidth = 1.75;

    public static readonly StyledProperty<string?> KeyProperty =
        AvaloniaProperty.Register<Icon, string?>(nameof(Key));

    public static readonly StyledProperty<double> SizeProperty =
        AvaloniaProperty.Register<Icon, double>(nameof(Size), 20);

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<Icon>();

    static Icon()
    {
        AffectsMeasure<Icon>(SizeProperty);
        AffectsRender<Icon>(KeyProperty, SizeProperty, ForegroundProperty);
    }

    public string? Key
    {
        get => GetValue(KeyProperty);
        set => SetValue(KeyProperty, value);
    }

    public double Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    public override void Render(DrawingContext context)
    {
        if (string.IsNullOrEmpty(Key) || Foreground is null)
        {
            return;
        }

        if (!this.TryFindResource("Icon." + Key, ActualThemeVariant, out var resource) || resource is not Geometry geometry)
        {
            return;
        }

        var scale = Size / Grid;
        var pen = new Pen(Foreground, StrokeWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            context.DrawGeometry(null, pen, geometry);
        }
    }
}
