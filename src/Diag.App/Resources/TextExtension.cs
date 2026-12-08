using Avalonia.Markup.Xaml;

namespace Diag.App.Resources;

/// <summary>The way views read text: <c>Text="{res:Text Some.Key}"</c>. No literal user text belongs in a view.</summary>
public sealed class TextExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => Text.Get(key);
}
