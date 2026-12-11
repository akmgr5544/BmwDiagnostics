namespace Diag.App.Shell;

/// <summary>Puts text on the system clipboard. Behind an interface so tests use a fake.</summary>
public interface IClipboardService
{
    Task SetTextAsync(string text, CancellationToken ct = default);
}
