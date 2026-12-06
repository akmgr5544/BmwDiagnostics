namespace Diag.Cli.Shared;

/// <summary>Where commands write and read. Injected so tests can capture output and supply what the owner types.</summary>
internal sealed record CliConsole(TextWriter Out, TextWriter Error, TextReader In);
