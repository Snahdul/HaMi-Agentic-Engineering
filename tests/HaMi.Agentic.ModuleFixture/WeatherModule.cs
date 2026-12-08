using HaMi.Agentic;

namespace HaMi.Agentic.ModuleFixture;

/// <summary>Separately compiled acceptance fixture; the host does not reference its type.</summary>
public sealed class WeatherModule(string prefix) : IAgentExecution<string>
{
    private sealed record Observation(int Sequence, long UtcTicks);
    private int sequence;

    /// <inheritdoc/>
    public OfferedCapability Capability { get; } = new("weather", "Weather dummy", ExecutionPolicy.CapabilityBound);

    /// <inheritdoc/>
    public Task<ExecutionResult<string>> ExecuteAsync(ExecutionGranted<string> authorization, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromResult<ExecutionResult<string>>(new ExecutionCancelled());
        if (!ReferenceEquals(authorization.Executor, this) || !ReferenceEquals(authorization.Route.Capability, Capability))
            return Task.FromResult<ExecutionResult<string>>(new ExecutionFailed());
        var observation = new Observation(Interlocked.Increment(ref sequence), DateTime.UtcNow.Ticks);
        return Task.FromResult(ExecutionCompleted<string>.Create($"{prefix}:{observation.Sequence}:{observation.UtcTicks}"));
    }
}
