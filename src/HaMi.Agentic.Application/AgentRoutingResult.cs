using Microsoft.Agents.AI;

namespace HaMi.Agentic.Application;

public union AgentRoutingResult(
    AgentSelected,
    IntentClarificationRequired,
    UnsupportedIntent,
    NoAgentCandidates,
    InvalidAgentCandidates,
    InvalidIntentPrompt,
    InvalidIntentResponse,
    IntentRecognitionFailed,
    IntentRecognitionCancelled);

public sealed record AgentSelected(string Intent, AIAgent Agent);
