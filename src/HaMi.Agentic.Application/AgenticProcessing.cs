using Microsoft.Agents.AI;

namespace HaMi.Agentic.Application;

public sealed class AgenticProcessing(AgenticApplication application, AgentExecution execution)
{
    /// <summary>Processes the input through routing and the authorized execution step.</summary>
    /// <remarks>
    /// The caller supplies stable, trusted offered and explicitly authorized instances.
    /// A routing proposal does not modify the authorization set.
    /// </remarks>
    public async Task<ProcessingResult> ProcessAsync(
        TextReader? input, int maxCharacters, IReadOnlyList<AIAgent> offered,
        IReadOnlyList<AIAgent> authorized, CancellationToken cancellationToken)
    {
        var routed = await application.ExecuteAsync(input, maxCharacters, offered, cancellationToken)
            .ConfigureAwait(false);
        return routed switch
        {
            AgentSelected selected => await ExecuteAsync(selected, authorized, cancellationToken).ConfigureAwait(false),
            InvalidInput x => x, ReadFailed x => x, InputLimitExceeded x => x, InputCancelled x => x,
            MissingInput x => x, BlankInput x => x, NoAgentsConfigured x => x,
            InvalidAgentCandidates x => x, InvalidIntentPrompt x => x, InvalidIntentResponse x => x,
            IntentRecognitionFailed x => x, IntentRecognitionCancelled x => x
        };
    }

    private async Task<ProcessingResult> ExecuteAsync(
        AgentSelected selection, IReadOnlyList<AIAgent> authorized, CancellationToken cancellationToken)
    {
        var result = await execution.ExecuteAsync(selection, authorized, cancellationToken).ConfigureAwait(false);
        return result switch
        {
            AgentExecutionCompleted x => x,
            AgentExecutionNotAuthorized x => x,
            InvalidAgentExecutionResponse x => x,
            AgentExecutionFailed x => x,
            AgentExecutionCancelled x => x
        };
    }
}
