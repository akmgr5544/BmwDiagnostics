namespace Diag.App.Shell;

/// <summary>Asks the owner where to save a text file and writes it there. Behind an interface so tests use a fake.</summary>
public interface IFileSaver
{
    /// <summary>Returns false when the owner cancelled the picker (nothing written). Throws when the write itself fails.</summary>
    Task<bool> SaveTextAsync(string suggestedName, string text, CancellationToken ct = default);
}
