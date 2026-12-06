using System.CommandLine;

namespace Diag.Cli.Shared;

/// <summary>The <c>--data-dir</c> option: where each car's data file lives.</summary>
internal sealed class StoreOptions
{
    public Option<string?> DataDir { get; } = new("--data-dir")
    {
        Description = "Folder for the saved fault lists and the activity log. Defaults to a folder in your user data.",
    };

    public void AddTo(Command command) => command.Options.Add(DataDir);

    public string Read(ParseResult parse) =>
        parse.GetValue(DataDir) ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Diag");
}
