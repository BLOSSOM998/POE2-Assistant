using Poe2MapSort.Core.Model;

namespace Poe2MapSort.Core.Planning;

public sealed record PlanSimulationResult(
    bool Success,
    StashSnapshot? FinalSnapshot,
    IReadOnlyList<Diagnostic> Diagnostics);

/// <summary>
/// Applies a plan to a logical copy of a snapshot. It verifies every move's source,
/// destination, fingerprint, bounds, and occupancy before changing the copy.
/// </summary>
public static class PlanSimulator
{
    public static PlanSimulationResult Simulate(StashSnapshot snapshot, OrganizationPlan plan)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(plan);

        var diagnostics = new List<Diagnostic>();
        if (!PlanState.TryBuild(snapshot, diagnostics, out var state) || state is null)
        {
            return new PlanSimulationResult(false, null, diagnostics);
        }

        if (plan.Steps is null)
        {
            diagnostics.Add(new Diagnostic(
                DiagnosticSeverity.Error,
                "missing-plan-steps",
                "The plan has no step collection."));
            return new PlanSimulationResult(false, null, diagnostics);
        }

        foreach (var step in plan.Steps)
        {
            if (!state.ApplyMove(step, diagnostics))
            {
                break;
            }
        }

        var success = diagnostics.All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error);
        return new PlanSimulationResult(
            success,
            success ? state.ToSnapshot() : null,
            diagnostics);
    }
}
