namespace HaMi.Agentic.Application;

public union ProcessingPreparationResult(
    NoAgentsConfigured,
    AgentSelectionRequired);

public sealed record NoAgentsConfigured;

public sealed record AgentSelectionRequired(ValidatedInput Input);
