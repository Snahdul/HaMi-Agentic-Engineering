namespace HaMi.Agentic.Application;

public union ApplicationResult(
    InvalidInput,
    ReadFailed,
    InputLimitExceeded,
    InputCancelled,
    MissingInput,
    BlankInput,
    NoAgentsConfigured,
    AgentSelected,
    InvalidAgentCandidates,
    InvalidIntentPrompt,
    InvalidIntentResponse,
    IntentRecognitionFailed,
    IntentRecognitionCancelled);

public sealed record NoAgentsConfigured;
