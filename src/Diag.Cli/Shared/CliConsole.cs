namespace Diag.Cli.Shared;

/// <summary>Where commands write. Injected so tests can capture output.</summary>
internal sealed record CliConsole(TextWriter Out, TextWriter Error);
