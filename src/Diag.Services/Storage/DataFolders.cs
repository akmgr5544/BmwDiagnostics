namespace Diag.Services.Storage;

/// <summary>Where this computer keeps the data for cars. The CLI and the app share the default folder; the demo car has its own.</summary>
public static class DataFolders
{
    /// <summary><c>&lt;user data folder&gt;/Diag</c>.</summary>
    public static string Default() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Diag");

    /// <summary>The demo car's folder inside <paramref name="dataDir"/>, so demo data never mixes with real cars.</summary>
    public static string Demo(string dataDir) => Path.Combine(dataDir, "demo");
}
