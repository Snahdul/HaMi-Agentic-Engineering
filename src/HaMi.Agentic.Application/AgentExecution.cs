using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace HaMi.Agentic.Application;

public sealed class AgentExecution
{
    /// <summary>
    /// Runs the selected agent once within the caller's authorized text-only scope.
    /// </summary>
    /// <remarks>
    /// Requires a valid selection and a stable, trusted collection of agent instances
    /// authorized for this request. The caller controls composition, lifetime and
    /// actual authorization, including the absence of tools and external effects.
    /// No session is reused, and no retry, routing or authorization is performed here.
    /// Cancellation does not undo work already performed by an agent.
    /// </remarks>
    public async Task<AgentExecutionResult> ExecuteAsync(
        AgentSelected selection,
        IReadOnlyList<AIAgent> authorizedAgents,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return new AgentExecutionCancelled();
        }

        if (!authorizedAgents.Any(agent => ReferenceEquals(agent, selection.Agent)))
        {
            return new AgentExecutionNotAuthorized();
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return new AgentExecutionCancelled();
        }

        AgentResponse response;
        try
        {
            response = await selection.Agent.RunAsync(selection.Input.Text,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new AgentExecutionCancelled();
        }
        catch (Exception)
        {
            return new AgentExecutionFailed();
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return new AgentExecutionCancelled();
        }

        if (response is null || response.FinishReason != ChatFinishReason.Stop ||
            response.Messages.Count != 1 || response.Messages[0] is not { } message ||
            message.Role != ChatRole.Assistant ||
            message.Contents.Any(content => content is not (TextContent or TextReasoningContent)))
        {
            return new InvalidAgentExecutionResponse();
        }

        var text = string.Concat(message.Contents.OfType<TextContent>().Select(content => content.Text));
        return string.IsNullOrWhiteSpace(text)
            ? new InvalidAgentExecutionResponse()
            : new AgentExecutionCompleted(text);
    }
}
