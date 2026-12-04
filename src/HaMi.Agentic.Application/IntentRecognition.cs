using System.Text.Json;
using Microsoft.Extensions.AI;

namespace HaMi.Agentic.Application;

public sealed class IntentRecognition(IChatClient client, string promptPath)
{
    public IntentRecognition(IChatClient client)
        : this(client, Path.Combine(AppContext.BaseDirectory, "Prompts", "IntentRecognition.prompty")) { }

    private const string ResponseSchema = """
        {
          "type": "object",
          "properties": {
            "status": { "type": "string", "enum": ["selected", "clarification", "unsupported"] },
            "intent": { "type": "string" },
            "candidateId": { "type": "string" },
            "question": { "type": "string" }
          },
          "required": ["status", "intent", "candidateId", "question"],
          "additionalProperties": false
        }
        """;

    /// <summary>
    /// Requests an intent and candidate proposal and validates the untrusted response.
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

        using var schema = JsonDocument.Parse(ResponseSchema);
        ChatMessage[] messages =
        [
            systemMessage,
            new(ChatRole.User, input.Text)
        ];
        var options = new ChatOptions
        {
            ResponseFormat = ChatResponseFormat.ForJsonSchema(schema.RootElement.Clone(), "intent_proposal"),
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

            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.String ||
                    property.Value.GetString() is not string value ||
                    !fields.TryAdd(property.Name, value))
                {
                    return new InvalidIntentResponse();
                }
            }

            if (fields.Count != 4 ||
                !fields.TryGetValue("status", out var status) ||
                !fields.TryGetValue("intent", out var intent) ||
                !fields.TryGetValue("candidateId", out var id) ||
                !fields.TryGetValue("question", out var question))
            {
                return new InvalidIntentResponse();
            }

            return status switch
            {
                "selected" when !string.IsNullOrWhiteSpace(intent) &&
                    question.Length == 0 && candidates.TryGetValue(id, out var candidate)
                    => new IntentRecognized(intent, candidate),
                "clarification" when intent.Length == 0 && id.Length == 0 &&
                    !string.IsNullOrWhiteSpace(question)
                    => new IntentClarificationRequired(question),
                "unsupported" when !string.IsNullOrWhiteSpace(intent) &&
                    id.Length == 0 && question.Length == 0
                    => new UnsupportedIntent(intent),
                _ => new InvalidIntentResponse()
            };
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
