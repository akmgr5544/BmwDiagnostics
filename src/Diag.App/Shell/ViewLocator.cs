using Avalonia.Controls;
using Avalonia.Controls.Templates;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Diag.App.Shell;

/// <summary>
/// Finds the view for a view model by name: <c>FooViewModel</c> is shown with <c>FooView</c> in the same namespace. A view
/// model without a view shows its type name, so the gap is visible instead of a crash.
/// </summary>
public sealed class ViewLocator : IDataTemplate
{
    public bool Match(object? data) => data is ObservableObject;

    public Control? Build(object? data)
    {
        if (data is null)
        {
            return null;
        }

        var viewModelType = data.GetType();
        var viewTypeName = viewModelType.FullName!.Replace("ViewModel", "View", StringComparison.Ordinal);
        var viewType = viewModelType.Assembly.GetType(viewTypeName);
        return viewType is not null && Activator.CreateInstance(viewType) is Control view
            ? view
            : new TextBlock { Text = $"No view found for {viewModelType.Name}" };
    }
}
