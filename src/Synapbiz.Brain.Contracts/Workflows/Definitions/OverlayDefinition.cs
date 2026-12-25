namespace Nuvora.Workflows.Contracts.Definitions;

/// <summary>Configured overlay state categories. None is an invalid, uninitialized value.</summary>
public enum OverlayStateKind
{
    None = 0,
    Stage = 1,
    Approval = 2,
}

/// <summary>Stage movement policies. None is an invalid, uninitialized value.</summary>
public enum MovementPolicy
{
    None = 0,
    Sequential = 1,
    Free = 2,
}

/// <summary>A state inside one overlay slot; a supplied Slot must match the overlay's slot.</summary>
public sealed record OverlayStateDefinition
{
    public required string Code { get; init; }
    public required string DisplayNameEn { get; init; }
    public required string DisplayNameEs { get; init; }
    public required OverlayStateKind Kind { get; init; }
    public string? RequiredPermission { get; init; }
    public string? EntryGuardKind { get; init; }
    public bool CanExit { get; init; } = true;
    public CanonicalSlot? Slot { get; init; }
}

/// <summary>An immutable version of an overlay in a tenant, branch and optional variant scope.</summary>
public sealed record OverlayDefinition
{
    public required Guid TenantId { get; init; }
    public Guid? BranchId { get; init; }
    public required string Module { get; init; }
    public required string AggregateType { get; init; }
    public required CanonicalSlot Slot { get; init; }
    public string? VariantKey { get; init; }
    public required int Version { get; init; }
    /// <summary>Immutable persisted identity, supplied by the runtime loader.</summary>
    public Guid VersionId { get; init; }
    public required MovementPolicy MovementPolicy { get; init; }
    public string? RoutingKind { get; init; }
    public required IReadOnlyList<OverlayStateDefinition> States { get; init; }
}
