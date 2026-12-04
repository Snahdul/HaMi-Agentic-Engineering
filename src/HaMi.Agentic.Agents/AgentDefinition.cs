using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace HaMi.Agentic.Agents;

/// <summary>Configuration of a trusted, versioned agent definition.</summary>
public sealed record AgentDefinition
{
    public string Kind { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string? Instructions { get; init; }

    public static async Task<AgentDefinition> LoadAsync(string path, CancellationToken cancellationToken)
    {
        var yaml = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        var definition = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .WithDuplicateKeyChecking()
            .Build()
            .Deserialize<AgentDefinition>(yaml);
        if (definition is null || definition.Kind != "Prompt" ||
            string.IsNullOrWhiteSpace(definition.Name) ||
            string.IsNullOrWhiteSpace(definition.Description))
            throw new InvalidDataException("Invalid agent definition.");
        return definition;
    }
}
