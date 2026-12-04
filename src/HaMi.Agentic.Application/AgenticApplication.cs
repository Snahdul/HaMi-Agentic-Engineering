using Microsoft.Agents.AI;

namespace HaMi.Agentic.Application;

public sealed class AgenticApplication(AgentRouting routing)
{
    /// <summary>
    /// Receives and validates text, then routes its intent to an offered agent.
    /// </summary>
    /// <remarks>
    /// Reception follows InputReceiver's ownership and cancellation contract.
    /// The caller supplies already constructed agents with trusted metadata and
    /// controls their lifetime. An empty offered set means NoAgentsConfigured
    /// for this invocation. Selection neither authorizes nor executes an agent.
    /// </remarks>
    public async Task<ApplicationResult> ExecuteAsync(
        TextReader? input,
        int maxCharacters,
        IReadOnlyList<AIAgent> agents,
        CancellationToken cancellationToken)
    {
        var received = await new InputReceiver().ReceiveAsync(
            input, maxCharacters, cancellationToken).ConfigureAwait(false);

        return received switch
        {
            TextReceived text => await ValidateAsync(text, agents, cancellationToken).ConfigureAwait(false),
            InvalidInput invalid => invalid,
            ReadFailed failed => failed,
            InputLimitExceeded exceeded => exceeded,
            InputCancelled cancelled => cancelled
        };
    }

    private async Task<ApplicationResult> ValidateAsync(
        TextReceived input,
        IReadOnlyList<AIAgent> agents,
        CancellationToken cancellationToken)
    {
        return ValidatedInput.Create(input) switch
        {
            ValidatedInput validated => await RouteAsync(validated, agents, cancellationToken).ConfigureAwait(false),
            MissingInput missing => missing,
            BlankInput blank => blank
        };
    }

    private async Task<ApplicationResult> RouteAsync(
        ValidatedInput input,
        IReadOnlyList<AIAgent> agents,
        CancellationToken cancellationToken)
    {
        var result = await routing.RouteAsync(input, agents, cancellationToken).ConfigureAwait(false);

        return result switch
        {
            AgentSelected selected => selected,
            IntentClarificationRequired clarification => clarification,
            UnsupportedIntent unsupported => unsupported,
            NoAgentCandidates => new NoAgentsConfigured(),
            InvalidAgentCandidates invalid => invalid,
            InvalidIntentPrompt invalid => invalid,
            InvalidIntentResponse invalid => invalid,
            IntentRecognitionFailed failed => failed,
            IntentRecognitionCancelled cancelled => cancelled
        };
    }
}
