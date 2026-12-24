using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using Nuvora.Decisions.Contracts.Kinds;
using Nuvora.Workflows.Contracts.Definitions;

namespace Nuvora.Workflows.Engine.Registry;

/// <summary>Host composition and read-only access to the canonical vocabulary.</summary>
public interface IWorkflowCanonicalRegistry
{
    IReadOnlyList<IWorkflowCanonicalDefinition> All { get; }
    void Register(IWorkflowCanonicalDefinition definition, Type canonicalStateType);
    void Freeze();
    bool TryGet(string moduleName, string aggregateType, [NotNullWhen(true)] out IWorkflowCanonicalDefinition? definition);
}

/// <summary>Creates the pure registry; production host wiring belongs to the runtime paquete.</summary>
public static class WorkflowCanonicalRegistries
{
    public static IWorkflowCanonicalRegistry Create(IEnumerable<string>? loadedModuleIds = null, IDecisionKindRegistry? decisionKinds = null) =>
        new WorkflowCanonicalRegistry(loadedModuleIds, decisionKinds);
}

/// <summary>Boot validation failure naming its definition and stable error code.</summary>
public sealed class WorkflowDefinitionException : InvalidOperationException
{
    public WorkflowDefinitionException() : this("Invalid canonical workflow definition.") { }
    public WorkflowDefinitionException(string message) : base(message) { }
    public WorkflowDefinitionException(string message, Exception innerException) : base(message, innerException) { }
    public WorkflowDefinitionException(string errorCode, string message) : base(message) => ErrorCode = errorCode;
    public string ErrorCode { get; } = "workflow.definition.invalid";
    public int StatusCode { get; } = 422;
}

internal sealed class WorkflowCanonicalRegistry(IEnumerable<string>? loadedModuleIds = null, IDecisionKindRegistry? decisionKinds = null) : IWorkflowCanonicalRegistry
{
    private readonly FrozenSet<string> _loadedModuleIds = (loadedModuleIds ?? []).ToFrozenSet(StringComparer.Ordinal);
    private readonly List<(IWorkflowCanonicalDefinition Definition, Type StateType)> _registrations = [];
    private FrozenDictionary<(string ModuleName, string AggregateType), IWorkflowCanonicalDefinition> _definitions =
        FrozenDictionary<(string ModuleName, string AggregateType), IWorkflowCanonicalDefinition>.Empty;
    private IReadOnlyList<IWorkflowCanonicalDefinition> _all = Array.AsReadOnly(Array.Empty<IWorkflowCanonicalDefinition>());
    private bool _frozen;

    public IReadOnlyList<IWorkflowCanonicalDefinition> All => _all;

    public void Register(IWorkflowCanonicalDefinition definition, Type canonicalStateType)
    {
        if (_frozen)
        {
            throw new InvalidOperationException("The canonical workflow registry is frozen.");
        }
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(canonicalStateType);
        if (!canonicalStateType.IsEnum)
        {
            throw new ArgumentException("The canonical state type must be an enum.", nameof(canonicalStateType));
        }
        _registrations.Add((definition, canonicalStateType));
    }

    public void Freeze()
    {
        if (_frozen)
        {
            return;
        }
        var definitions = new Dictionary<(string ModuleName, string AggregateType), IWorkflowCanonicalDefinition>();
        foreach (var (definition, stateType) in _registrations)
        {
            CanonicalDefinitionValidator.Validate(definition, stateType, _loadedModuleIds, decisionKinds);
            var snapshot = new FrozenCanonicalDefinition(definition);
            var key = (snapshot.ModuleName, snapshot.AggregateType);
            if (!definitions.TryAdd(key, snapshot))
            {
                throw CanonicalDefinitionValidator.Refuse(definition, "duplicate", "The module and aggregate pair is already registered.");
            }
        }
        _definitions = definitions.ToFrozenDictionary();
        _all = Array.AsReadOnly(definitions.Values.OrderBy(definition => definition.ModuleName, StringComparer.Ordinal)
            .ThenBy(definition => definition.AggregateType, StringComparer.Ordinal).ToArray());
        _registrations.Clear();
        _frozen = true;
    }

    public bool TryGet(string moduleName, string aggregateType, [NotNullWhen(true)] out IWorkflowCanonicalDefinition? definition) =>
        _definitions.TryGetValue((moduleName, aggregateType), out definition);

    private sealed class FrozenCanonicalDefinition : IWorkflowCanonicalDefinition
    {
        internal FrozenCanonicalDefinition(IWorkflowCanonicalDefinition definition)
        {
            ModuleName = definition.ModuleName;
            AggregateType = definition.AggregateType;
            CanonicalStates = Array.AsReadOnly(definition.CanonicalStates.ToArray());
            Transitions = Array.AsReadOnly(definition.Transitions.ToArray());
            OverlayInsertionPoints = Array.AsReadOnly(definition.OverlayInsertionPoints.ToArray());
            OverlayInjectionBlocked = definition.OverlayInjectionBlocked.ToFrozenSet();
            ExitBlockedWhileInOverlay = definition.ExitBlockedWhileInOverlay.ToFrozenSet();
            VariantDimension = definition.VariantDimension;
            Permissions = definition.Permissions;
            AllowedGuardKinds = FreezeKinds(definition.AllowedGuardKinds);
            AllowedRoutingKinds = FreezeKinds(definition.AllowedRoutingKinds);
        }

        public string ModuleName { get; }
        public string AggregateType { get; }
        public IReadOnlyList<string> CanonicalStates { get; }
        public IReadOnlyList<CanonicalSlot> Transitions { get; }
        public IReadOnlyList<OverlayInsertionPoint> OverlayInsertionPoints { get; }
        public IReadOnlySet<CanonicalSlot> OverlayInjectionBlocked { get; }
        public IReadOnlySet<CanonicalSlot> ExitBlockedWhileInOverlay { get; }
        public string? VariantDimension { get; }
        public WorkflowPermissions Permissions { get; }
        public IReadOnlyDictionary<CanonicalSlot, IReadOnlySet<string>> AllowedGuardKinds { get; }
        public IReadOnlyDictionary<CanonicalSlot, IReadOnlySet<string>> AllowedRoutingKinds { get; }

        private static FrozenDictionary<CanonicalSlot, IReadOnlySet<string>> FreezeKinds(
            IReadOnlyDictionary<CanonicalSlot, IReadOnlySet<string>> kinds) =>
            kinds.ToFrozenDictionary(pair => pair.Key, pair => (IReadOnlySet<string>)pair.Value.ToFrozenSet(StringComparer.Ordinal));
    }
}
