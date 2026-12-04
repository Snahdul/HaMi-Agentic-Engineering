namespace HaMi.Agentic.Application;

public sealed record AgentCandidate(string Id, string Description);

public union IntentRecognitionResult(
    IntentRecognized,
    NoAgentCandidates,
    InvalidAgentCandidates,
    InvalidIntentPrompt,
    InvalidIntentResponse,
    IntentRecognitionFailed,
    IntentRecognitionCancelled);

public sealed record IntentRecognized(AgentCandidate Candidate);
public sealed record NoAgentCandidates;
public sealed record InvalidAgentCandidates;
public sealed record InvalidIntentPrompt;
public sealed record InvalidIntentResponse;
public sealed record IntentRecognitionFailed;
public sealed record IntentRecognitionCancelled;
