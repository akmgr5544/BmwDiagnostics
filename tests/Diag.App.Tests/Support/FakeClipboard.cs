using Diag.App.Shell;

namespace Diag.App.Tests.Support;

/// <summary>A clipboard that remembers the last text it was given.</summary>
public sealed class FakeClipboard : IClipboardService
{
    public string? Text { get; private set; }

    public Task SetTextAsync(string text, CancellationToken ct = default)
    {
        Text = text;
        return Task.CompletedTask;
    }
}
