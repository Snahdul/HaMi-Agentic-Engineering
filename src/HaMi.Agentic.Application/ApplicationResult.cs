namespace HaMi.Agentic.Application;

public union ApplicationResult(
    InvalidInput,
    ReadFailed,
    InputLimitExceeded,
    InputCancelled,
    MissingInput,
    BlankInput,
    NoAgentsConfigured,
    AgentSelectionRequired);
