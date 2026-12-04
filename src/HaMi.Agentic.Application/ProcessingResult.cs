namespace HaMi.Agentic.Application;

// The complete use case returns either a reception/routing failure or an execution
// outcome. An intermediate AgentSelected is not a completed processing result.
public union ProcessingResult(
    InvalidInput, ReadFailed, InputLimitExceeded, InputCancelled,
    MissingInput, BlankInput, NoAgentsConfigured, InvalidAgentCandidates,
    InvalidIntentPrompt, InvalidIntentResponse, IntentRecognitionFailed, IntentRecognitionCancelled,
    AgentExecutionCompleted, AgentExecutionNotAuthorized, InvalidAgentExecutionResponse,
    AgentExecutionFailed, AgentExecutionCancelled);
