using System.Runtime.CompilerServices;

namespace HaMi.Agentic;

/// <summary>The outcome of the explicit permission decision, before execution.</summary>
/// <typeparam name="T">The primary output type of the proposed executor.</typeparam>
public union ExecutionAuthorization<T>(ExecutionGranted<T>, ExecutionDenied, ExecutionAuthorizationFailed)
    where T : notnull;

/// <summary>The technical outcome of an authorized execution attempt.</summary>
/// <typeparam name="T">The primary output type.</typeparam>
/// <remarks>Completion is not proof of domain success; denied authorization is not an execution outcome.</remarks>
public union ExecutionResult<T>(ExecutionCompleted<T>, ExecutionFailed, ExecutionCancelled)
    where T : notnull;

/// <summary>Executes one specifically authorized capability.</summary>
/// <typeparam name="T">The primary output type.</typeparam>
public interface IAgentExecution<T> where T : notnull
{
    /// <summary>Gets the capability instance bound to this executor; its identity must remain stable.</summary>
    OfferedCapability Capability { get; }
    /// <summary>Attempts execution within the scope of the supplied grant.</summary>
    /// <param name="authorization">The grant bound to this exact executor and selected route.</param>
    /// <param name="cancellationToken">The request to stop further execution; cancellation does not undo effects.</param>
    /// <returns>Technical completion with output, failure, or cancellation.</returns>
    Task<ExecutionResult<T>> ExecuteAsync(ExecutionGranted<T> authorization, CancellationToken cancellationToken = default);
}

/// <summary>A permission grant binding one selected route to one concrete executor.</summary>
/// <typeparam name="T">The primary output type of the authorized executor.</typeparam>
/// <remarks>Issued by trusted composition, not by routing or model output. This in-process binding is not a cryptographic security boundary.</remarks>
public sealed class ExecutionGranted<T> where T : notnull
{
    private ExecutionGranted(RouteSelected route, IAgentExecution<T> executor)
    {
        Route = route;
        Executor = executor;
    }

    /// <summary>Gets the original selected route and its associated intent.</summary>
    public RouteSelected Route { get; }
    /// <summary>Gets the exact authorized executor instance.</summary>
    public IAgentExecution<T> Executor { get; }

    // Called by trusted composition with an explicit permission decision for
    // this exact route and executor; routing alone never issues a grant.
    /// <summary>Evaluates explicit permission for the selected route and matching executor.</summary>
    /// <param name="route">The original selected route.</param>
    /// <param name="executor">The proposed executor with the exact selected capability instance.</param>
    /// <param name="permits">The trusted permission decision; null means permission is not granted.</param>
    /// <returns>A bound grant, denial, or technical authorization failure. No execution is initiated.</returns>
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

/// <summary>Permission was not granted, including a missing permission decision or mismatched capability.</summary>
public sealed class ExecutionDenied;
/// <summary>The authorization decision could not be completed technically; no permission was granted.</summary>
public sealed class ExecutionAuthorizationFailed;

/// <summary>A technically completed execution with a present primary output.</summary>
/// <typeparam name="T">The primary output type.</typeparam>
/// <remarks>Does not establish that the user's goal was fulfilled.</remarks>
public sealed class ExecutionCompleted<T> where T : notnull
{
    private ExecutionCompleted(T output) => Output = output;
    /// <summary>Gets the primary output produced by the execution.</summary>
    public T Output { get; }
    /// <summary>Represents a completed execution if its primary output is present.</summary>
    /// <param name="output">The projected primary output.</param>
    /// <returns>Completion with the supplied output, or <see cref="ExecutionFailed"/> for an absent or unreadable output.</returns>
    /// <remarks>A union with no contained value is absent, even when the union itself is a non-null value type. This does not validate domain semantics.</remarks>
    public static ExecutionResult<T> Create(T? output)
    {
        if (output is null)
            return new ExecutionFailed();

        try
        {
            // Native unions can have an empty default value despite T : notnull.
            if (output is IUnion { Value: null })
                return new ExecutionFailed();
        }
        catch (Exception)
        {
            // A custom union that cannot expose its value cannot establish a primary output.
            return new ExecutionFailed();
        }

        return new ExecutionCompleted<T>(output);
    }
}
/// <summary>The authorized execution attempt failed technically or violated its execution contract.</summary>
public sealed class ExecutionFailed;
/// <summary>Execution was cancelled before its outcome was accepted.</summary>
/// <remarks>Does not imply reversal of effects already initiated.</remarks>
public sealed class ExecutionCancelled;
