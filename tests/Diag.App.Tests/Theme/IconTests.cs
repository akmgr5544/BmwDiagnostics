using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Diag.App.Theme;

namespace Diag.App.Tests.Theme;

public class IconTests
{
    private static readonly string[] Keys =
    [
        "LayoutDashboard", "Activity", "TriangleAlert", "Wrench", "Settings", "ShieldCheck", "Lock", "Check",
        "Play", "Eraser", "RotateCcw", "BatteryCharging", "BatteryMedium", "Droplet", "Plug", "Cable", "Search",
        "Unplug", "Car", "ChevronDown", "Gauge", "CircleHelp",
        "CircleCheck", "OctagonAlert", "WifiOff", "ChevronRight", "Download", "RefreshCw", "ArrowLeft", "Copy",
    ];

    [AvaloniaFact]
    public void Icon_WithKnownKey_HasDesiredSizeEqualToSize()
    {
        var icon = new Icon { Key = "Check", Size = 18 };

        icon.Measure(new Size(100, 100));

        Assert.Equal(new Size(18, 18), icon.DesiredSize);
    }

    [AvaloniaFact]
    public void Icon_WithUnknownKey_DoesNotThrowAndRendersNothing()
    {
        var icon = new Icon { Key = "NoSuchIcon", Foreground = Brushes.Black };

        icon.Measure(new Size(100, 100));
        icon.Arrange(new Rect(0, 0, 20, 20));
        using var bitmap = new RenderTargetBitmap(new PixelSize(20, 20));
        var exception = Record.Exception(() => bitmap.Render(icon));

        Assert.Null(exception);
    }

    [AvaloniaFact]
    public void Icons_EveryNamedKeyIsDefinedAsStreamGeometry()
    {
        foreach (var key in Keys)
        {
            Assert.True(Application.Current!.TryGetResource("Icon." + key, null, out var value), $"Icon.{key} is not defined");
            Assert.IsType<StreamGeometry>(value);
        }
    }
}
