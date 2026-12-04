using Microsoft.Agents.AI;

namespace HaMi.Agentic.Application;

public union AgentRoutingResult(
    AgentSelected,
    NoAgentCandidates,
    InvalidAgentCandidates,
    InvalidIntentPrompt,
    InvalidIntentResponse,
    IntentRecognitionFailed,
    IntentRecognitionCancelled);

public sealed record AgentSelected(ValidatedInput Input, AIAgent Agent);
