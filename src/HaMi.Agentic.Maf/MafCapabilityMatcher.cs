using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace HaMi.Agentic.Maf;

// The composition caller supplies a client authorized for semantic matching only.
/// <summary>Uses native MAF structured output to match a goal against the supplied capability descriptions.</summary>
/// <param name="authorizedClient">The client authorized by trusted composition for semantic matching.</param>
/// <remarks>No tools are offered. Routing subsequently validates and binds returned candidate identifiers.</remarks>
public sealed class MafCapabilityMatcher(IChatClient authorizedClient) : ICapabilityMatcher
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
    /// <remarks>Uses the embedded matching instructions and rejects unsuccessful or malformed structured responses.</remarks>
    public async Task<CapabilityMatchResult> MatchAsync(
        string goal, IReadOnlyList<OfferedCapability> capabilities, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return new CapabilityMatchCancelled();
        try
        {
            using var stream = typeof(MafCapabilityMatcher).Assembly.GetManifestResourceStream("CapabilityMatching.v1.txt")!;
            using var reader = new StreamReader(stream);
            var agent = new ChatClientAgent(authorizedClient, new ChatClientAgentOptions
            {
                UseProvidedChatClientAsIs = true,
                ChatOptions = new ChatOptions { ToolMode = ChatToolMode.None }
            });
            var input = JsonSerializer.Serialize(new
            {
                goal,
                capabilities = capabilities.Select(c => new
                {
                    id = c.Id,
                    description = c.Description,
                    executionPolicy = c.ExecutionPolicy.ToString()
                })
            });
            ChatMessage[] messages =
            [
                new(ChatRole.System, await reader.ReadToEndAsync(cancellationToken)),
                new(ChatRole.User, input)
            ];
            var response = await agent.RunAsync<MatchOutput>(messages,
                serializerOptions: OutputOptions, cancellationToken: cancellationToken);
            if (cancellationToken.IsCancellationRequested)
                return new CapabilityMatchCancelled();
            if (response.FinishReason != ChatFinishReason.Stop)
                return new CapabilityMatchFailed();

            var output = response.Result;
            if (output is null || output.SuitableCandidates is null)
                return new CapabilityMatchFailed();
            return new CapabilitiesMatched(Array.AsReadOnly(output.SuitableCandidates));
        }
        catch (OperationCanceledException)
        {
            return new CapabilityMatchCancelled();
        }
        catch (Exception)
        {
            return new CapabilityMatchFailed();
        }
    }

    private sealed class MatchOutput
    {
        public required string[] SuitableCandidates { get; init; }
    }
}
