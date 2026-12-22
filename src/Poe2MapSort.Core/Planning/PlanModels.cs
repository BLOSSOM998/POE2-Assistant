using Poe2MapSort.Core.Model;

namespace Poe2MapSort.Core.Planning;

public enum OrganizationMode
{
    Classify,
    Rebuild
}

public enum MovePhase
{
    Classify,
    ToStaging,
    ToFinal
}

public sealed record ItemLocation(
    string RegionId,
    GridCell Cell);

public sealed record MoveStep(
    string ItemId,
    string Fingerprint,
    ItemLocation From,
    ItemLocation To,
    MovePhase Phase);

public sealed record PlanAssignment(
    string ItemId,
    string? GroupId,
    string? TargetRegionId);

public sealed record OrganizationPlan(
    OrganizationMode Mode,
    IReadOnlyList<string> ManagedRegionIds,
    string? StagingRegionId,
    IReadOnlyList<MoveStep> Steps,
    IReadOnlyList<PlanAssignment> Assignments);

public sealed record PlanResult(
    OrganizationPlan? Plan,
    IReadOnlyList<Diagnostic> Diagnostics)
{
    public bool Succeeded =>
        Plan is not null &&
        Diagnostics.All(diagnostic => diagnostic.Severity != DiagnosticSeverity.Error);
}

public sealed record ClassificationRequest(
    IReadOnlyList<string> ManagedRegionIds);

public sealed record RebuildRequest(
    IReadOnlyList<string> ManagedRegionIds,
    string StagingRegionId);
