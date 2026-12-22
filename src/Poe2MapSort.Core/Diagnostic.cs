namespace Poe2MapSort.Core;

public enum DiagnosticSeverity
{
    Info,
    Warning,
    Error
}

/// <summary>
/// A reviewable problem or warning. Errors prevent a generated plan from being returned.
/// </summary>
public sealed record Diagnostic(
    DiagnosticSeverity Severity,
    string Code,
    string Message,
    string? ItemId = null,
    string? RegionId = null);
