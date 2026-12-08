
using Diag.Services.Actions;
using Diag.Services.Safety;

namespace Diag.Cli.Shared;

/// <summary>Asks the owner questions in the terminal. Only "y" or "yes" is a yes; anything else, including the input ending, is a no.</summary>
internal sealed class ConsolePrompt(CliConsole console) : IActionPrompt
{
    private int _step;

    // The terminal keeps its output as it was: refusals and questions already say everything, so the check list isn't printed.
    public Task ShowChecksAsync(GuardResult check, CancellationToken ct) => Task.CompletedTask;

    public async Task<bool> ConfirmAsync(ActionSummary summary, CancellationToken ct)
    {
        await console.Out.WriteLineAsync(summary.Title);
        foreach (var line in summary.Lines)
        {
            await console.Out.WriteLineAsync(line);
        }

        return await AskYesNoAsync("Continue?", ct);
    }

    public Task<bool> ConfirmFactAsync(OwnerFact fact, CancellationToken ct) => AskYesNoAsync(fact.Question, ct);

    public async Task<bool> WaitForStepAsync(string instruction, CancellationToken ct)
    {
        await console.Out.WriteLineAsync($"Step {++_step}: {instruction}");
        await console.Out.WriteAsync("Press Enter when done, or type q to stop. ");
        var line = await console.In.ReadLineAsync(ct);
        if (line is null)
        {
            await console.Out.WriteLineAsync();
        }

        return line is not null && !line.Trim().Equals("q", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<bool> AskYesNoAsync(string question, CancellationToken ct)
    {
        await console.Out.WriteAsync($"{question} [y/N] ");
        var line = await console.In.ReadLineAsync(ct);
        if (line is null)
        {
            await console.Out.WriteLineAsync();
            return false;
        }

        var answer = line.Trim();
        return answer.Equals("y", StringComparison.OrdinalIgnoreCase) || answer.Equals("yes", StringComparison.OrdinalIgnoreCase);
    }
}
