namespace HaMi.Agentic.Application;

public sealed record AgentCandidate(string Id, string Description);

public union IntentRecognitionResult(
    IntentRecognized,
    IntentClarificationRequired,
    UnsupportedIntent,
    NoAgentCandidates,
    InvalidAgentCandidates,
    InvalidIntentPrompt,
    InvalidIntentResponse,
    IntentRecognitionFailed,
    IntentRecognitionCancelled);

public sealed record IntentRecognized(string Intent, AgentCandidate Candidate);
public sealed record IntentClarificationRequired(string Question);
public sealed record UnsupportedIntent(string Intent);
public sealed record NoAgentCandidates;
public sealed record InvalidAgentCandidates;
public sealed record InvalidIntentPrompt;
public sealed record InvalidIntentResponse;
public sealed record IntentRecognitionFailed;
public sealed record IntentRecognitionCancelled;
