namespace HaMi.Agentic;

/// <summary>The terminal outcome of one processing run, never an intermediate success.</summary>
/// <typeparam name="T">The primary output type of this composition.</typeparam>
/// <remarks>
/// Component outcomes are preserved; component cancellation is represented by
/// <see cref="ProcessingCancelled"/>. Execution completion is not acceptance of the
/// domain result. Coordination failures are distinct from component failures.
/// </remarks>
public union ProcessingResult<T>(InputMissing, BlankInput, IntentUnclear, IntentRecognitionFailed,
    RouteSelectionRequired, NoSuitableRoute, RoutingFailed, ExecutionDenied, ExecutionAuthorizationFailed,
    ExecutionCompleted<T>, ExecutionFailed, ProcessingCancelled, ProcessingCoordinationFailed) where T : notnull;

/// <summary>Processing was cancelled before a terminal outcome was accepted.</summary>
/// <remarks>Cancellation prevents further calls but does not reverse effects already initiated.</remarks>
public sealed class ProcessingCancelled;

/// <summary>Processing could not satisfy its coordination or dependency-binding contract.</summary>
/// <remarks>Not a substitute for an explicitly returned component failure or cancellation.</remarks>
public sealed class ProcessingCoordinationFailed;

/// <summary>Coordinates one request through the existing component contracts.</summary>
/// <typeparam name="T">The primary output type shared by the supplied executors for this composition.</typeparam>
/// <param name="recognition">The trusted intent recognition dependency.</param>
/// <param name="routing">Routing configured with the trusted capability matcher.</param>
/// <param name="executors">Actual executable instances, with stable, unique capability identities.</param>
/// <param name="permits">The explicit permission decision for the exact route and executor.</param>
/// <param name="preferredCapabilityIds">Explicit routing preferences, or an empty list.</param>
/// <remarks>
/// The trusted host supplies and maintains the dependencies; it must not mutate
/// their identities during a run. An empty offer is valid. The service neither
/// resolves dependencies from a container nor interprets domain output.
/// </remarks>
public sealed class AgentProcessing<T>(IIntentRecognition recognition, AgentRouting routing,
    IReadOnlyList<IAgentExecution<T>> executors, Func<RouteSelected, IAgentExecution<T>, bool> permits,
    IReadOnlyList<string> preferredCapabilityIds) where T : notnull
{
    /// <summary>Processes one delimited input, continuing only on the predecessor's successful contract outcome.</summary>
    /// <param name="input">The original text; null and blank inputs have explicit terminal outcomes.</param>
    /// <param name="cancellationToken">The cancellation request for this run, observed at component boundaries.</param>
    /// <returns>The first accepted terminal outcome, preserving the component result and its primary output.</returns>
    /// <remarks>
    /// Only a grant for the exact selected executor permits execution. Each reached step is invoked at most once.
    /// Cancellation observed before terminal acceptance takes precedence; later cancellation does not change
    /// the accepted result or undo effects. Unexpected dependency failures are coordination failures, not
    /// domain failures. Fatal runtime or process failures are outside the return guarantee.
    /// </remarks>
    public async Task<ProcessingResult<T>> ProcessAsync(string? input, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return new ProcessingCancelled();

        try
        {
            var reception = InputReception.Receive(input);
            if (cancellationToken.IsCancellationRequested)
                return new ProcessingCancelled();
            return reception switch
            {
                InputReceived received => await ValidateAsync(received, cancellationToken),
                InputMissing missing => missing,
                null => new ProcessingCoordinationFailed()
            };
        }
        catch (Exception)
        {
            // POST06/07: an unexpected dependency exception is not evidence of cancellation by itself.
            return cancellationToken.IsCancellationRequested ? new ProcessingCancelled() : new ProcessingCoordinationFailed();
        }
    }

    private async Task<ProcessingResult<T>> ValidateAsync(InputReceived received, CancellationToken token)
    {
        if (token.IsCancellationRequested)
            return new ProcessingCancelled();
        var validation = ValidatedInput.Create(received);
        if (token.IsCancellationRequested)
            return new ProcessingCancelled();
        return validation switch
        {
            ValidatedInput validated => await RecognizeAsync(validated, token),
            BlankInput blank => blank,
            null => new ProcessingCoordinationFailed()
        };
    }

    private async Task<ProcessingResult<T>> RecognizeAsync(ValidatedInput input, CancellationToken token)
    {
        if (token.IsCancellationRequested)
            return new ProcessingCancelled();

        // PRE02/03: reject an unusable offer before any semantic/model call.
        if (recognition is null || routing is null || permits is null ||
            !TryCaptureOffer(out var offer, out var preferences))
            return token.IsCancellationRequested ? new ProcessingCancelled() : new ProcessingCoordinationFailed();

        if (token.IsCancellationRequested)
            return new ProcessingCancelled();
        var result = await recognition.RecognizeAsync(input, token);
        if (token.IsCancellationRequested)
            return new ProcessingCancelled();
        return result switch
        {
            IntentRecognized intent when ReferenceEquals(intent.Input, input) => await RouteAsync(intent, offer, preferences, token),
            IntentRecognized _ => new ProcessingCoordinationFailed(),
            IntentUnclear unclear => unclear,
            IntentRecognitionFailed failed => failed,
            IntentRecognitionCancelled => new ProcessingCancelled(),
            null => new ProcessingCoordinationFailed()
        };
    }

    private async Task<ProcessingResult<T>> RouteAsync(IntentRecognized intent,
        Dictionary<OfferedCapability, IAgentExecution<T>> offer, string[] preferences, CancellationToken token)
    {
        if (token.IsCancellationRequested)
            return new ProcessingCancelled();
        var result = await routing.RouteAsync(intent, Array.AsReadOnly(offer.Keys.ToArray()), preferences, token);
        if (token.IsCancellationRequested)
            return new ProcessingCancelled();
        return result switch
        {
            RouteSelected route => await AuthorizeAsync(route, offer, token),
            RouteSelectionRequired selection => selection,
            NoSuitableRoute missing => missing,
            RoutingFailed failed => failed,
            RoutingCancelled => new ProcessingCancelled(),
            null => new ProcessingCoordinationFailed()
        };
    }

    private async Task<ProcessingResult<T>> AuthorizeAsync(RouteSelected route,
        Dictionary<OfferedCapability, IAgentExecution<T>> offer, CancellationToken token)
    {
        if (token.IsCancellationRequested)
            return new ProcessingCancelled();

        // INV02: matching IDs alone cannot substitute another executable instance.
        if (!offer.TryGetValue(route.Capability, out var executor) || !ReferenceEquals(executor.Capability, route.Capability))
            return token.IsCancellationRequested ? new ProcessingCancelled() : new ProcessingCoordinationFailed();

        if (token.IsCancellationRequested)
            return new ProcessingCancelled();
        var decision = ExecutionGranted<T>.Authorize(route, executor, permits);
        if (token.IsCancellationRequested)
            return new ProcessingCancelled();
        return decision switch
        {
            ExecutionGranted<T> grant => await ExecuteAsync(grant, token),
            ExecutionDenied denied => denied,
            ExecutionAuthorizationFailed failed => failed,
            null => new ProcessingCoordinationFailed()
        };
    }

    private static async Task<ProcessingResult<T>> ExecuteAsync(ExecutionGranted<T> grant, CancellationToken token)
    {
        if (token.IsCancellationRequested)
            return new ProcessingCancelled();

        // The permission callback must not change the authorized binding before dispatch.
        if (!ReferenceEquals(grant.Executor.Capability, grant.Route.Capability))
            return token.IsCancellationRequested ? new ProcessingCancelled() : new ProcessingCoordinationFailed();

        if (token.IsCancellationRequested)
            return new ProcessingCancelled();
        var result = await grant.Executor.ExecuteAsync(grant, token);
        // POST05/06: this observation is the terminal acceptance boundary.
        if (token.IsCancellationRequested)
            return new ProcessingCancelled();
        return result switch
        {
            ExecutionCompleted<T> completed => completed,
            ExecutionFailed failed => failed,
            ExecutionCancelled => new ProcessingCancelled(),
            null => new ProcessingCoordinationFailed()
        };
    }

    private bool TryCaptureOffer(out Dictionary<OfferedCapability, IAgentExecution<T>> offer, out string[] preferences)
    {
        offer = new(ReferenceEqualityComparer.Instance);
        preferences = [];
        if (executors is null || preferredCapabilityIds is null)
            return false;

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var executor in executors.ToArray())
        {
            if (executor is null)
                return false;
            var capability = executor.Capability;
            if (capability is null || !ValidId(capability.Id) ||
                string.IsNullOrWhiteSpace(capability.Description) || !Enum.IsDefined(capability.ExecutionPolicy) ||
                !ids.Add(capability.Id) || !offer.TryAdd(capability, executor))
                return false;
        }

        preferences = preferredCapabilityIds.ToArray();
        var preferenceIds = new HashSet<string>(StringComparer.Ordinal);
        return preferences.All(id => ValidId(id) && preferenceIds.Add(id));
    }

    private static bool ValidId(string? id) =>
        !string.IsNullOrWhiteSpace(id) && string.Equals(id, id.Trim(), StringComparison.Ordinal);
}
