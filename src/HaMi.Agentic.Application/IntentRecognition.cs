using System.Text.Json;
using Microsoft.Extensions.AI;

namespace HaMi.Agentic.Application;

public sealed class IntentRecognition(IChatClient client, string promptPath)
{
    public IntentRecognition(IChatClient client)
        : this(client, Path.Combine(AppContext.BaseDirectory, "Prompts", "IntentRecognition.prompty")) { }

    /// <summary>
    /// Requests a routing proposal and validates the untrusted response.
    /// </summary>
    /// <remarks>
    /// Requires a validated input, a non-null client configured without automatic tool
    /// execution, and a stable candidate collection while taking its snapshot.
    /// Does not resolve agents, authorize or execute operations, retry, or own the client.
    /// </remarks>
    public async Task<IntentRecognitionResult> RecognizeAsync(
        ValidatedInput input,
        IReadOnlyList<AgentCandidate> candidates,
        CancellationToken cancellationToken)
    {
        var offered = candidates.ToArray();
        if (offered.Length == 0)
        {
            return new NoAgentCandidates();
        }

        var byId = new Dictionary<string, AgentCandidate>(StringComparer.Ordinal);
        foreach (var candidate in offered)
        {
            if (candidate is null || string.IsNullOrWhiteSpace(candidate.Id) ||
                string.IsNullOrWhiteSpace(candidate.Description) ||
                !byId.TryAdd(candidate.Id, candidate))
            {
                return new InvalidAgentCandidates();
            }
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return new IntentRecognitionCancelled();
        }

        var prompt = await IntentPrompt.PrepareAsync(
            promptPath, JsonSerializer.Serialize(offered), cancellationToken).ConfigureAwait(false);
        return prompt switch
        {
            IntentPromptPrepared prepared => await RequestProposalAsync(
                prepared.Message, input, byId, cancellationToken).ConfigureAwait(false),
            InvalidIntentPrompt invalid => invalid,
            IntentRecognitionCancelled cancelled => cancelled
        };
    }

    private async Task<IntentRecognitionResult> RequestProposalAsync(
        ChatMessage systemMessage,
        ValidatedInput input,
        IReadOnlyDictionary<string, AgentCandidate> byId,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return new IntentRecognitionCancelled();
        }

        var schema = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            properties = new { route = new { type = "string", @enum = byId.Keys.ToArray() } },
            required = new[] { "route" },
            additionalProperties = false
        });
        ChatMessage[] messages =
        [
            systemMessage,
            new(ChatRole.User, input.Text)
        ];
        var options = new ChatOptions
        {
            ResponseFormat = ChatResponseFormat.ForJsonSchema(schema, "route"),
            ToolMode = ChatToolMode.None
        };

        ChatResponse response;
        try
        {
            response = await client.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new IntentRecognitionCancelled();
        }
        catch (Exception)
        {
            return new IntentRecognitionFailed();
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return new IntentRecognitionCancelled();
        }

        if (response is null || response.FinishReason != ChatFinishReason.Stop ||
            response.Messages.Count != 1 || response.Messages[0].Role != ChatRole.Assistant ||
            response.Messages[0].Contents.Any(content => content is not (TextContent or TextReasoningContent)))
        {
            return new InvalidIntentResponse();
        }

        // Reasoning is not proposal output. Never interpret it as a decision or a tool request.
        var output = string.Concat(response.Messages[0].Contents.OfType<TextContent>().Select(content => content.Text));
        return ValidateProposal(output, byId);
    }

    private static IntentRecognitionResult ValidateProposal(
        string json, IReadOnlyDictionary<string, AgentCandidate> candidates)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return new InvalidIntentResponse();
            }

            var fields = document.RootElement.EnumerateObject().ToArray();
            if (fields.Length != 1 || !fields[0].NameEquals("route") ||
                fields[0].Value.ValueKind != JsonValueKind.String ||
                fields[0].Value.GetString() is not string id ||
                !candidates.TryGetValue(id, out var candidate))
            {
                return new InvalidIntentResponse();
            }

            return new IntentRecognized(candidate);
        }
        catch (JsonException)
        {
            return new InvalidIntentResponse();
        }
        catch (InvalidOperationException)
        {
            // JsonDocument defers decoding escaped strings and property names.
            // An unpaired surrogate is invalid untrusted response data.
            return new InvalidIntentResponse();
        }
    }
}
