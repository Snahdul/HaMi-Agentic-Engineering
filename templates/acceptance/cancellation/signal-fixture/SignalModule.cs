using HaMi.Agentic;

public sealed class SignalModule : IAgentExecution<string>, IAsyncDisposable
{
    public OfferedCapability Capability { get; } =
        new("signal", "Synthetic cancellable operation.", ExecutionPolicy.CapabilityBound);

    public async Task<ExecutionResult<string>> ExecuteAsync(ExecutionGranted<string> authorization,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested) return new ExecutionCancelled();
        if (!ReferenceEquals(authorization.Executor, this) ||
            !ReferenceEquals(authorization.Route.Capability, Capability)) return new ExecutionFailed();
        Console.WriteLine("CLI_GATE_ENTERED");
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await gate.Task.WaitAsync(cancellationToken);
        throw new InvalidOperationException("The synthetic gate must never complete normally.");
    }

    public ValueTask DisposeAsync()
    {
        Console.WriteLine("CLI_FIXTURE_DISPOSED");
        return ValueTask.CompletedTask;
    }
}
