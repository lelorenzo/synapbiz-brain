namespace Nuvora.Workflows.Contracts.Runtime;

/// <summary>The module context that owns one canonical aggregate's lifecycle and decision evidence.</summary>
public sealed record WorkflowParticipantRegistration(string ModuleName, string AggregateType, Type ContextType);
