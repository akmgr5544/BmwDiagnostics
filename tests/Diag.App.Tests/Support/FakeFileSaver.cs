using Diag.App.Shell;

namespace Diag.App.Tests.Support;

/// <summary>A file saver that remembers what it was asked to save; it can pretend the owner cancelled or the write failed.</summary>
public sealed class FakeFileSaver : IFileSaver
{
    public bool Result { get; set; } = true;

    public Exception? Throws { get; set; }

    public string? Name { get; private set; }

    public string? Text { get; private set; }

    public int Calls { get; private set; }

    public Task<bool> SaveTextAsync(string suggestedName, string text, CancellationToken ct = default)
    {
        Calls++;
        if (Throws is not null)
        {
            throw Throws;
        }

        Name = suggestedName;
        Text = text;
        return Task.FromResult(Result);
    }
}
