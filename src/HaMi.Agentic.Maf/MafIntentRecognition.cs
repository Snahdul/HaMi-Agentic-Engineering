using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace HaMi.Agentic.Maf;

// The composition caller supplies a client authorized for this specific recognition operation.
/// <summary>Uses native MAF structured output to recognize the intended goal from validated input.</summary>
/// <param name="authorizedClient">The client authorized by trusted composition for intent recognition.</param>
/// <remarks>No tools are offered. A recognized result remains bound to the supplied input instance.</remarks>
public sealed class MafIntentRecognition(IChatClient authorizedClient) : IIntentRecognition
{
    private static readonly JsonSerializerOptions OutputOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true
    };

    /// <inheritdoc/>
    /// <remarks>Uses the embedded recognition instructions and maps unsuccessful or malformed structured responses to a technical failure.</remarks>
    public async Task<IntentRecognitionResult> RecognizeAsync(ValidatedInput input, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return new IntentRecognitionCancelled();

        try
        {
            using var stream = typeof(MafIntentRecognition).Assembly.GetManifestResourceStream("IntentRecognition.v1.txt")!;
            using var reader = new StreamReader(stream);
            var agent = new ChatClientAgent(authorizedClient, new ChatClientAgentOptions
            {
                UseProvidedChatClientAsIs = true,
                ChatOptions = new ChatOptions { ToolMode = ChatToolMode.None }
            });
            ChatMessage[] messages =
            [
                new(ChatRole.System, await reader.ReadToEndAsync(cancellationToken)),
                new(ChatRole.User, input.Text)
            ];
            var response = await agent.RunAsync<IntentOutput>(messages,
                serializerOptions: OutputOptions, cancellationToken: cancellationToken);

            if (cancellationToken.IsCancellationRequested)
                return new IntentRecognitionCancelled();
            if (response.FinishReason != ChatFinishReason.Stop)
                return new IntentRecognitionFailed();

            var output = response.Result;
            if (output is null || output.Goal is null)
                return new IntentRecognitionFailed();
            if (output.Recognized)
                return IntentRecognized.Create(input, output.Goal);
            return output.Goal.Length == 0 ? new IntentUnclear() : new IntentRecognitionFailed();
        }
        catch (OperationCanceledException)
        {
            return new IntentRecognitionCancelled();
        }
        catch (Exception)
        {
            return new IntentRecognitionFailed();
        }
    }

    private sealed class IntentOutput
    {
        public required bool Recognized { get; init; }
        public required string Goal { get; init; }
    }
}
