using Microsoft.Agents.AI;

namespace HaMi.Agentic.Application;

public sealed class AgentRouting(IntentRecognition recognition)
{
    /// <summary>
    /// Proposes a suitable agent and binds the validated proposal to the original instance.
    /// </summary>
    /// <remarks>
    /// Requires already constructed agents with trusted, locally readable metadata and a
    /// stable collection while taking its snapshot. The caller controls composition and
    /// lifetime. Selection is neither authorization nor execution.
    /// </remarks>
    public async Task<AgentRoutingResult> RouteAsync(
        ValidatedInput input,
        IReadOnlyList<AIAgent> agents,
        CancellationToken cancellationToken)
    {
        var offered = agents.ToArray();
        if (offered.Length == 0)
        {
            return new NoAgentCandidates();
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return new IntentRecognitionCancelled();
        }

        var candidates = offered.Select(agent =>
            new AgentCandidate(agent.Id, agent.Description ?? string.Empty)).ToArray();

        var proposal = await recognition.RecognizeAsync(input, candidates, cancellationToken)
            .ConfigureAwait(false);

        return proposal switch
        {
            IntentRecognized recognized => new AgentSelected(
                recognized.Intent, offered[Array.IndexOf(candidates, recognized.Candidate)]),
            IntentClarificationRequired clarification => clarification,
            UnsupportedIntent unsupported => unsupported,
            NoAgentCandidates none => none,
            InvalidAgentCandidates invalid => invalid,
            InvalidIntentPrompt invalid => invalid,
            InvalidIntentResponse invalid => invalid,
            IntentRecognitionFailed failed => failed,
            IntentRecognitionCancelled cancelled => cancelled
        };
    }
}
