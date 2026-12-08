using HaMi.Agentic;
using Microsoft.Extensions.Configuration;

// Test-only, independently compiled module. No dependency on the generated host.
public sealed class WeatherModule(IConfiguration configuration) : IAgentExecution<string>
{
    private int sequence;
    public OfferedCapability Capability { get; } = new("weather", "Synthetic weather test value only; no real weather data.", ExecutionPolicy.CapabilityBound);

    public Task<ExecutionResult<string>> ExecuteAsync(ExecutionGranted<string> authorization, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromResult<ExecutionResult<string>>(new ExecutionCancelled());
        if (!ReferenceEquals(authorization.Executor, this) || !ReferenceEquals(authorization.Route.Capability, Capability) ||
            string.IsNullOrWhiteSpace(configuration["FixturePrefix"]))
            return Task.FromResult<ExecutionResult<string>>(new ExecutionFailed());
        return Task.FromResult(ExecutionCompleted<string>.Create($"{configuration["FixturePrefix"]}:{Interlocked.Increment(ref sequence)}:{DateTime.UtcNow.Ticks}"));
    }
}
