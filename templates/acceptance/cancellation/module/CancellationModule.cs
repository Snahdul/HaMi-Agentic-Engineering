using HaMi.Agentic;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

// Trusted, separately loaded acceptance fixture. AppContext is confined to this
// isolated test process; no production test hook and no new authority.
public sealed class CancellationModule : IAgentExecution<string>, IAsyncDisposable
{
    private readonly string mode;
    private readonly int[] counts;
    private readonly TaskCompletionSource entered;
    private readonly TaskCompletionSource release;
    public OfferedCapability Capability { get; } =
        new("context", "Synthetic authorized context acquisition.", ExecutionPolicy.CapabilityBound);

    public CancellationModule(IConfiguration config, IHostApplicationLifetime lifetime)
    {
        mode = config["CancellationFixtureMode"] ?? throw new InvalidOperationException();
        counts = (int[])AppContext.GetData("HaMi85.Counts")!;
        entered = (TaskCompletionSource)AppContext.GetData("HaMi85.Entered")!;
        release = (TaskCompletionSource)AppContext.GetData("HaMi85.Release")!;
        AppContext.SetData("HaMi85.Stop", (Action)lifetime.StopApplication);
        Interlocked.Increment(ref counts[0]);
        if (mode == "composition")
        {
            entered.SetResult();
            release.Task.WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
        }
    }

    public async Task<ExecutionResult<string>> ExecuteAsync(ExecutionGranted<string> authorization,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested) return new ExecutionCancelled();
        if (!ReferenceEquals(authorization.Executor, this) ||
            !ReferenceEquals(authorization.Route.Capability, Capability)) return new ExecutionFailed();
        Interlocked.Increment(ref counts[1]); // authorized dispatch
        if (mode is "acquisition" or "host-stop")
        {
            Interlocked.Increment(ref counts[2]); // synthetic read starts
            entered.SetResult();
            await release.Task.WaitAsync(cancellationToken);
            Interlocked.Increment(ref counts[3]); // completed read, forbidden after cancellation
        }
        return ExecutionCompleted<string>.Create("CONTEXT_FIXTURE");
    }

    public async ValueTask DisposeAsync()
    {
        Interlocked.Increment(ref counts[4]);
        if (mode == "late")
        {
            entered.SetResult();
            await release.Task.WaitAsync(TimeSpan.FromSeconds(15));
        }
        if (mode == "foreign-dispose") throw new OperationCanceledException("Unrelated disposal fault");
    }
}
