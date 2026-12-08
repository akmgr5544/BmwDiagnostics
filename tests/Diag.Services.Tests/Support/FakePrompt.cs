
using Diag.Services.Actions;
using Diag.Services.Safety;

namespace Diag.Services.Tests.Support;

/// <summary>A prompt that answers from the test and remembers what it was asked. <c>stopAtStep</c> (1-based) makes the owner stop at that step.</summary>
internal sealed class FakePrompt(bool confirmSummary = true, bool confirmFacts = true, int? stopAtStep = null) : IActionPrompt
{
    private int _steps;

    public List<string> Asked { get; } = [];

    /// <summary>Everything the runner did to the prompt, in order: <c>checks</c>, <c>fact:&lt;key&gt;</c>, <c>summary</c>, <c>step:&lt;text&gt;</c>.</summary>
    public List<string> Events { get; } = [];

    /// <summary>The guard results the runner showed (kept apart from <see cref="Asked"/>, which holds only questions).</summary>
    public List<GuardResult> ChecksShown { get; } = [];

    public List<ActionSummary> Summaries { get; } = [];

    public Task ShowChecksAsync(GuardResult check, CancellationToken ct)
    {
        Events.Add("checks");
        ChecksShown.Add(check);
        return Task.CompletedTask;
    }

    public Task<bool> ConfirmAsync(ActionSummary summary, CancellationToken ct)
    {
        Asked.Add("summary");
        Events.Add("summary");
        Summaries.Add(summary);
        return Task.FromResult(confirmSummary);
    }

    public Task<bool> ConfirmFactAsync(OwnerFact fact, CancellationToken ct)
    {
        Asked.Add("fact:" + fact.Key);
        Events.Add("fact:" + fact.Key);
        return Task.FromResult(confirmFacts);
    }

    public Task<bool> WaitForStepAsync(string instruction, CancellationToken ct)
    {
        Asked.Add("step:" + instruction);
        Events.Add("step:" + instruction);
        return Task.FromResult(++_steps != stopAtStep);
    }
}
