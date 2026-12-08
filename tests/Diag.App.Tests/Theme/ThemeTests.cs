using System.Text.Json;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Diag.App.Theme;

namespace Diag.App.Tests.Theme;

public class ThemeTests
{
    private static readonly string[] Names =
        ["bg", "surface", "border", "text", "muted", "accent", "accentSoft", "onAccent", "ok", "okSoft", "warn", "warnSoft", "stop", "stopSoft", "accentFill", "mutedDisabled", "borderStrong", "stopFill"];

    private static string ResourceKey(string tokenName) => "Brush." + char.ToUpperInvariant(tokenName[0]) + tokenName[1..];

    private static Color Colour(string tokenName, ThemeVariant variant)
    {
        var found = Application.Current!.TryGetResource(ResourceKey(tokenName), variant, out var value);
        Assert.True(found, $"{ResourceKey(tokenName)} is not defined for {variant}");
        return Assert.IsAssignableFrom<ISolidColorBrush>(value).Color;
    }

    private static JsonElement ExportedTokens()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Diag.slnx")))
        {
            directory = directory.Parent;
        }

        var path = Path.Combine(directory!.FullName, "docs", "design", "tokens.json");
        return JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("colors");
    }

    /// <summary>WCAG relative luminance contrast ratio.</summary>
    private static double Contrast(Color a, Color b)
    {
        static double Channel(byte value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        static double Luminance(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);

        var (high, low) = (Math.Max(Luminance(a), Luminance(b)), Math.Min(Luminance(a), Luminance(b)));
        return (high + 0.05) / (low + 0.05);
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Tokens_EveryColourIsDefinedInLightAndDark(string theme)
    {
        var variant = theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark;

        foreach (var name in Names)
        {
            Colour(name, variant);
        }
    }

    [AvaloniaFact]
    public void Tokens_MatchTheExportedValues()
    {
        var exported = ExportedTokens();

        foreach (var name in Names)
        {
            Assert.Equal(Color.Parse(exported.GetProperty(name).GetProperty("light").GetString()!), Colour(name, ThemeVariant.Light));
            Assert.Equal(Color.Parse(exported.GetProperty(name).GetProperty("dark").GetString()!), Colour(name, ThemeVariant.Dark));
        }
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Tokens_TextPairsReachAA(string theme)
    {
        var variant = theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark;
        (string Fg, string Bg)[] pairs =
        [
            ("text", "bg"), ("text", "surface"), ("muted", "bg"), ("muted", "surface"),
            ("mutedDisabled", "surface"), ("mutedDisabled", "bg"), ("mutedDisabled", "accentSoft"),
            ("accent", "surface"), ("accent", "accentSoft"), ("ok", "okSoft"), ("warn", "warnSoft"), ("stop", "stopSoft"), ("stop", "surface"),
            ("onAccent", "accentFill"), ("onAccent", "stopFill"),
            ("muted", "accentSoft"), ("ok", "surface"), ("warn", "surface"), ("muted", "border"),
        ];

        foreach (var (fg, bg) in pairs)
        {
            var ratio = Contrast(Colour(fg, variant), Colour(bg, variant));
            Assert.True(ratio >= 4.5, $"{theme}: {fg} on {bg} is {ratio:F2}:1");
        }

        foreach (var bg in new[] { "surface", "bg" })
        {
            var ratio = Contrast(Colour("borderStrong", variant), Colour(bg, variant));
            Assert.True(ratio >= 3.0, $"{theme}: borderStrong on {bg} is {ratio:F2}:1");
        }
    }

    [AvaloniaFact]
    public void Tokens_JsonContainsEveryNameForBothThemes()
    {
        var exported = ExportedTokens();

        foreach (var name in Names)
        {
            Assert.True(exported.TryGetProperty(name, out var entry), $"tokens.json is missing {name}");
            Assert.True(entry.TryGetProperty("light", out _), $"{name} has no light value");
            Assert.True(entry.TryGetProperty("dark", out _), $"{name} has no dark value");
        }
    }

    [AvaloniaFact]
    public void Apply_Dark_SetsTheDarkVariant()
    {
        new ThemeService(Application.Current!).Apply(ThemeChoice.Dark);

        Assert.Equal(ThemeVariant.Dark, Application.Current!.RequestedThemeVariant);
    }

    [AvaloniaFact]
    public void Apply_Light_SetsTheLightVariant()
    {
        new ThemeService(Application.Current!).Apply(ThemeChoice.Light);

        Assert.Equal(ThemeVariant.Light, Application.Current!.RequestedThemeVariant);
    }

    [AvaloniaFact]
    public void Apply_System_UsesTheDefaultVariant()
    {
        var service = new ThemeService(Application.Current!);
        service.Apply(ThemeChoice.Dark);

        service.Apply(ThemeChoice.System);

        Assert.Equal(ThemeVariant.Default, Application.Current!.RequestedThemeVariant);
    }
}
