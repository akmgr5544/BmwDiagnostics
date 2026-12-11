using Diag.Knowledge.Model;
using Diag.Services.HealthCheck.Model;

namespace Diag.App.Features.HealthCheck;

/// <summary>
/// One line of the Health check list: a fault code, or a control unit that did not answer (or could not be read).
/// <paramref name="Fault"/> and <paramref name="Module"/> point back into the report for the Problem detail screen.
/// </summary>
public sealed record ProblemRow(
    Severity Severity,
    string PillText,
    string Title,
    string Subtitle,
    bool IsFault,
    bool IsNoReply,
    ModuleResult Module,
    FoundFault? Fault);
