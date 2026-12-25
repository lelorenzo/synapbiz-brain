namespace Nuvora.Workflows.Contracts.Definitions;

/// <summary>A directed edge of the owning aggregate's closed canonical graph.</summary>
public sealed record CanonicalSlot(string From, string To);

/// <summary>A canonical edge at which an overlay may be inserted.</summary>
public sealed record OverlayInsertionPoint(CanonicalSlot Slot, bool Required = false);

/// <summary>Permissions declared by the module that owns the canonical definition.</summary>
public sealed record WorkflowPermissions(string Read, string Author, string Approve, string BranchAuthor);

/// <summary>Module-owned canonical vocabulary and overlay constraints, frozen by the registry at startup.</summary>
public interface IWorkflowCanonicalDefinition
{
    string ModuleName { get; }
    string AggregateType { get; }
    IReadOnlyList<string> CanonicalStates { get; }
    IReadOnlyList<CanonicalSlot> Transitions { get; }
    IReadOnlyList<OverlayInsertionPoint> OverlayInsertionPoints { get; }
    IReadOnlySet<CanonicalSlot> OverlayInjectionBlocked { get; }
    IReadOnlySet<CanonicalSlot> ExitBlockedWhileInOverlay { get; }
    string? VariantDimension { get; }
    WorkflowPermissions Permissions { get; }
    IReadOnlyDictionary<CanonicalSlot, IReadOnlySet<string>> AllowedGuardKinds { get; }
    IReadOnlyDictionary<CanonicalSlot, IReadOnlySet<string>> AllowedRoutingKinds { get; }
}

/// <summary>Host registration of a module's definition and the closed enum whose vocabulary it declares.</summary>
public sealed record WorkflowCanonicalRegistration(IWorkflowCanonicalDefinition Definition, Type CanonicalStateType);
