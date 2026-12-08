namespace HaMi.Agentic;

public union ExecutionAuthorization<T>(ExecutionGranted<T>, ExecutionDenied, ExecutionAuthorizationFailed)
    where T : notnull;

public union ExecutionResult<T>(ExecutionCompleted<T>, ExecutionFailed, ExecutionCancelled)
    where T : notnull;

public interface IAgentExecution<T> where T : notnull
{
    OfferedCapability Capability { get; }
    Task<ExecutionResult<T>> ExecuteAsync(ExecutionGranted<T> authorization, CancellationToken cancellationToken = default);
}

public sealed class ExecutionGranted<T> where T : notnull
{
    private ExecutionGranted(RouteSelected route, IAgentExecution<T> executor)
    {
        Route = route;
        Executor = executor;
    }

    public RouteSelected Route { get; }
    public IAgentExecution<T> Executor { get; }

    // Called by trusted composition with an explicit permission decision for
    // this exact route and executor; routing alone never issues a grant.
    public static ExecutionAuthorization<T> Authorize(RouteSelected route, IAgentExecution<T> executor,
        Func<RouteSelected, IAgentExecution<T>, bool>? permits)
    {
        try
        {
            if (!ReferenceEquals(route.Capability, executor.Capability) ||
                permits is null || !permits(route, executor))
                return new ExecutionDenied();
            return new ExecutionGranted<T>(route, executor);
        }
        catch (Exception)
        {
            return new ExecutionAuthorizationFailed();
        }
    }
}

public sealed class ExecutionDenied;
public sealed class ExecutionAuthorizationFailed;

public sealed class ExecutionCompleted<T> where T : notnull
{
    private ExecutionCompleted(T output) => Output = output;
    public T Output { get; }
    public static ExecutionResult<T> Create(T? output) =>
        output is null ? new ExecutionFailed() : new ExecutionCompleted<T>(output);
}
public sealed class ExecutionFailed;
public sealed class ExecutionCancelled;
