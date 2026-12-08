namespace HaMi.Agentic;

/// <summary>The terminal outcome of composing one agent offer.</summary>
/// <typeparam name="T">The shared primary output type.</typeparam>
public union AgentCompositionResult<T>(AgentCompositionCompleted<T>, AgentCompositionFailed, AgentCompositionCancelled) where T : notnull;

/// <summary>A complete read-only snapshot of actually composed executors; an empty snapshot is valid.</summary>
/// <typeparam name="T">The shared primary output type.</typeparam>
public sealed class AgentCompositionCompleted<T> where T : notnull
{
    private AgentCompositionCompleted(IReadOnlyList<IAgentExecution<T>> executors) => Executors = executors;

    /// <summary>Gets the snapshot; each trusted executor must preserve its capability identity for its lifetime.</summary>
    public IReadOnlyList<IAgentExecution<T>> Executors { get; }

    /// <summary>Validates and captures an offer without executing or authorizing its members.</summary>
    /// <param name="executors">The executors supplied by trusted composition.</param>
    /// <returns>A complete snapshot or failure, never a partial offer.</returns>
    public static AgentCompositionResult<T> Create(IEnumerable<IAgentExecution<T>> executors)
    {
        try
        {
            var snapshot = executors.ToArray();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var executor in snapshot)
            {
                if (executor is null)
                    return new AgentCompositionFailed("offer", "");
                var capability = executor.Capability;
                if (capability is null || string.IsNullOrWhiteSpace(capability.Id) ||
                    capability.Id != capability.Id.Trim() || string.IsNullOrWhiteSpace(capability.Description) ||
                    !Enum.IsDefined(capability.ExecutionPolicy) || !ids.Add(capability.Id) ||
                    !ReferenceEquals(capability, executor.Capability))
                    return new AgentCompositionFailed("offer", "");
            }
            return new AgentCompositionCompleted<T>(Array.AsReadOnly(snapshot));
        }
        catch (Exception)
        {
            return new AgentCompositionFailed("offer", "");
        }
    }
}

/// <summary>Composition failed; no offer was published. Diagnostics exclude definition content and exception messages.</summary>
/// <param name="Phase">The failed composition phase.</param>
/// <param name="Source">The source file name, or empty for a source-independent failure.</param>
public sealed record AgentCompositionFailed(string Phase, string Source);

/// <summary>Cancellation was observed before composition was accepted; no offer was published.</summary>
public sealed class AgentCompositionCancelled;
