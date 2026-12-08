using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;
using System.Runtime.Loader;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace HaMi.Agentic.Maf;

/// <summary>Composes trusted local agent definitions and explicitly admitted modules using native MAF and host DI.</summary>
public static class MafAgentComposition
{
    /// <summary>Composes one startup snapshot using the host's dependencies.</summary>
    /// <typeparam name="T">The primary output type shared by the composed executors.</typeparam>
    /// <param name="definitionsDirectory">An existing trusted directory of native tool-free MAF Prompt YAML files.</param>
    /// <param name="trustedModulePaths">Explicitly admitted absolute DLL paths, including trust in their dependencies.</param>
    /// <param name="services">The host service provider used for module constructor injection.</param>
    /// <param name="client">The host-selected chat client; the caller retains ownership.</param>
    /// <param name="project">The host-selected projection of the native final response.</param>
    /// <param name="cancellationToken">Cancellation observed before accepting a complete snapshot.</param>
    /// <returns>Complete validated offer, failure, or cancellation. No authorization or execution occurs here.</returns>
    /// <remarks>
    /// The caller controls the lifetime of successful module instances and supplied dependencies.
    /// The admitted files must remain unchanged during composition. Modules are trusted in-process code,
    /// not sandboxed. No unadmitted DLL is loaded. On failure owned module instances are disposed
    /// where possible; already loaded assemblies can remain until process exit.
    /// </remarks>
    public static async Task<AgentCompositionResult<T>> ComposeAsync<T>(string definitionsDirectory,
        IReadOnlyList<string> trustedModulePaths, IServiceProvider services, IChatClient client,
        Func<ChatMessage, T?> project, CancellationToken cancellationToken = default) where T : notnull
    {
        var token = cancellationToken;
        var executors = new List<IAgentExecution<T>>();
        var ownedModules = new List<IAgentExecution<T>>();
        var accepted = false;
        var phase = "source";
        var source = "";
        try
        {
            if (token.IsCancellationRequested)
                return new AgentCompositionCancelled();
            if (string.IsNullOrWhiteSpace(definitionsDirectory) || !Directory.Exists(definitionsDirectory) ||
                trustedModulePaths is null || services is null || client is null || project is null)
                return new AgentCompositionFailed(phase, source);

            // Validate all definition files and the explicit module list before loading code.
            var definitions = new List<(string Source, string Instructions, OfferedCapability Capability)>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var path in Directory.EnumerateFiles(definitionsDirectory, "*.yaml", new EnumerationOptions
            { RecurseSubdirectories = false, MatchCasing = MatchCasing.CaseSensitive, IgnoreInaccessible = false, AttributesToSkip = 0 }).Order(StringComparer.Ordinal))
            {
                if (token.IsCancellationRequested)
                    return new AgentCompositionCancelled();
                phase = "definition";
                source = Path.GetFileName(path);
                var yaml = await File.ReadAllTextAsync(path, token);
                if (!TryReadAllowedDefinition(yaml, out var id, out var description, out var instructions) || !ids.Add(id))
                    return token.IsCancellationRequested ? new AgentCompositionCancelled() : new AgentCompositionFailed(phase, source);
                definitions.Add((source, instructions, new OfferedCapability(id, description, ExecutionPolicy.ModelEnabled)));
            }
            phase = "module-admission";
            source = "";
            var modules = trustedModulePaths.ToArray();
            var uniquePaths = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            foreach (var path in modules)
            {
                if (token.IsCancellationRequested)
                    return new AgentCompositionCancelled();
                if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
                    !Path.GetExtension(path).Equals(".dll", StringComparison.OrdinalIgnoreCase) ||
                    !File.Exists(path) || !uniquePaths.Add(Path.GetFullPath(path)))
                    return token.IsCancellationRequested ? new AgentCompositionCancelled() : new AgentCompositionFailed(phase, "");
            }

            phase = "native-agent";
            foreach (var definition in definitions)
            {
                if (token.IsCancellationRequested)
                    return new AgentCompositionCancelled();
                source = definition.Source;
                var result = await MafAgentExecution<T>.ComposePromptAsync(definition.Instructions, definition.Capability, client, project, token);
                if (result.Value is AgentCompositionCompleted<T> complete)
                    executors.AddRange(complete.Executors);
                else
                    return token.IsCancellationRequested ? new AgentCompositionCancelled() : result switch
                    {
                        AgentCompositionFailed failed => new AgentCompositionFailed(failed.Phase, source),
                        AgentCompositionCancelled => new AgentCompositionCancelled(),
                        AgentCompositionCompleted<T> => new AgentCompositionFailed("native-agent", source)
                    };
            }

            phase = "module";
            foreach (var path in modules)
            {
                if (token.IsCancellationRequested)
                    return new AgentCompositionCancelled();
                source = Path.GetFileName(path);
                var fullPath = Path.GetFullPath(path);
                var context = new ModuleLoadContext<T>(fullPath);
                var assembly = context.LoadFromAssemblyPath(fullPath);
                var exported = assembly.GetExportedTypes().Where(t => t.IsClass && !t.IsAbstract &&
                    !t.ContainsGenericParameters && typeof(IAgentExecution<T>).IsAssignableFrom(t)).ToArray();
                if (exported.Length != 1)
                    return token.IsCancellationRequested ? new AgentCompositionCancelled() : new AgentCompositionFailed(phase, source);
                if (token.IsCancellationRequested)
                    return new AgentCompositionCancelled();
                // Native DI resolves the trusted module's dependencies.
                var executor = (IAgentExecution<T>)ActivatorUtilities.CreateInstance(services, exported[0]);
                ownedModules.Add(executor);
                executors.Add(executor);
            }
            phase = "offer";
            source = "";
            var snapshot = AgentCompositionCompleted<T>.Create(executors);
            if (token.IsCancellationRequested)
                return new AgentCompositionCancelled();
            accepted = snapshot.Value is AgentCompositionCompleted<T>;
            return snapshot;
        }
        catch (Exception)
        {
            return token.IsCancellationRequested ? new AgentCompositionCancelled() : new AgentCompositionFailed(phase, source);
        }
        finally
        {
            if (!accepted)
                foreach (var module in ownedModules)
                    try
                    {
                        if (module is IAsyncDisposable asyncDisposable)
                            await asyncDisposable.DisposeAsync();
                        else if (module is IDisposable disposable)
                            disposable.Dispose();
                    }
                    catch (Exception)
                    {
                        // A failed composition still cannot publish a partial offer.
                    }
        }
    }

    // Decode the admitted native Prompt fields once. Unknown/duplicate keys
    // are rejected by YamlDotNet; the MAF factory receives native metadata,
    // never a second, potentially differently interpreted YAML document.
    private static bool TryReadAllowedDefinition(string yaml, out string id, out string description, out string instructions)
    {
        id = description = instructions = "";
        var deserializer = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .WithDuplicateKeyChecking()
            .Build();
        var definition = deserializer.Deserialize<PromptDefinition>(yaml);
        if (definition is null || definition.Kind != "Prompt" ||
            string.IsNullOrWhiteSpace(definition.Name) || definition.Name != definition.Name.Trim() ||
            string.IsNullOrWhiteSpace(definition.Description) || string.IsNullOrWhiteSpace(definition.Instructions))
            return false;
        id = definition.Name;
        description = definition.Description;
        instructions = definition.Instructions;
        return true;
    }

    private sealed class PromptDefinition
    {
        public string? Kind { get; set; }
        public string? Name { get; set; }
        public string? Description { get; set; }
        public string? Instructions { get; set; }
    }

    // Native resolver preserves shared contract identities across module load contexts.
    private sealed class ModuleLoadContext<T>(string path) : AssemblyLoadContext where T : notnull
    {
        private readonly AssemblyDependencyResolver resolver = new(path);

        protected override Assembly? Load(AssemblyName name)
        {
            foreach (var shared in new[] { typeof(IAgentExecution<>).Assembly, typeof(T).Assembly })
            {
                if (name.Name != shared.GetName().Name)
                    continue;
                if (name.FullName != shared.FullName)
                    throw new FileLoadException("Shared contract identity mismatch.");
                return shared;
            }
            var resolved = resolver.ResolveAssemblyToPath(name);
            return resolved is null ? null : LoadFromAssemblyPath(resolved);
        }
    }
}
