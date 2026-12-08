namespace HaMi.Agentic;
/// <summary>Describes the offered capability's intended mode of execution, not a permission grant.</summary>
public enum ExecutionPolicy
{
    /// <summary>Execution is limited to the designated capability; no unrestricted model-based fallback.</summary>
    CapabilityBound = 0,
    /// <summary>Model-based task processing is intended within the designated capability and authorized scope.</summary>
    ModelEnabled = 1
}
/// <summary>Describes a capability actually offered by trusted composition.</summary>
/// <param name="Id">The nonblank, trimmed identifier, unique within the offer.</param>
/// <param name="Description">The nonblank semantic description used for suitability matching.</param>
/// <param name="ExecutionPolicy">The intended execution mode; does not grant execution rights.</param>
/// <remarks>Routing validates the metadata; the concrete instance is preserved for subsequent binding.</remarks>
public sealed record OfferedCapability(string Id, string Description, ExecutionPolicy ExecutionPolicy);
/// <summary>The outcome of selecting a suitable offered capability, without authorizing execution.</summary>
public union AgentRoutingResult(RouteSelected, RouteSelectionRequired, NoSuitableRoute, RoutingFailed, RoutingCancelled);
/// <summary>One suitable capability was selected for the recognized intent.</summary>
/// <remarks>Selection does not authorize or execute the capability.</remarks>
public sealed class RouteSelected
{
    internal RouteSelected(IntentRecognized intent, OfferedCapability capability) { Intent = intent; Capability = capability; }
    /// <summary>Gets the original recognized intent instance.</summary>
    public IntentRecognized Intent { get; }
    /// <summary>Gets the exact selected capability instance from the offer.</summary>
    public OfferedCapability Capability { get; }
}
/// <summary>Several suitable capabilities remain without a unique preferred selection.</summary>
public sealed class RouteSelectionRequired
{
    internal RouteSelectionRequired(IntentRecognized intent, IReadOnlyList<OfferedCapability> capabilities) { Intent = intent; Capabilities = capabilities; }
    /// <summary>Gets the original recognized intent instance.</summary>
    public IntentRecognized Intent { get; }
    /// <summary>Gets the suitable offered instances in ordinal identifier order.</summary>
    public IReadOnlyList<OfferedCapability> Capabilities { get; }
}
/// <summary>No suitable capability was found in the actual offer.</summary>
public sealed class NoSuitableRoute
{
    internal NoSuitableRoute(IntentRecognized intent) { Intent = intent; }
    /// <summary>Gets the recognized intent for which no suitable capability was found.</summary>
    public IntentRecognized Intent { get; }
}
/// <summary>Routing failed technically or encountered invalid offer, preference, or match data.</summary>
public sealed class RoutingFailed;
/// <summary>Routing returned a cancellation outcome.</summary>
public sealed class RoutingCancelled;
/// <summary>The semantic matching outcome before routing binds candidate identities.</summary>
public union CapabilityMatchResult(CapabilitiesMatched, CapabilityMatchFailed, CapabilityMatchCancelled);
/// <summary>Candidate identifiers returned by semantic matching, not yet validated or selected by routing.</summary>
/// <param name="Ids">Identifiers of suitable offered capabilities; empty means no match.</param>
public sealed record CapabilitiesMatched(IReadOnlyList<string> Ids);
/// <summary>Semantic matching or conversion of the match result failed technically.</summary>
public sealed class CapabilityMatchFailed;
/// <summary>Semantic matching returned a cancellation outcome.</summary>
public sealed class CapabilityMatchCancelled;
/// <summary>Determines suitable candidate identifiers from a recognized goal and an actual capability offer.</summary>
public interface ICapabilityMatcher
{
    /// <summary>Matches the goal against the supplied capabilities without executing any of them.</summary>
    /// <param name="goal">The recognized, nonblank goal.</param>
    /// <param name="capabilities">The offered capabilities to consider.</param>
    /// <param name="cancellationToken">Cancellation request for matching.</param>
    /// <returns>Suitable identifiers, technical matching failure, or cancellation.</returns>
    Task<CapabilityMatchResult> MatchAsync(string goal, IReadOnlyList<OfferedCapability> capabilities, CancellationToken cancellationToken = default);
}
/// <summary>Validates an offer and selects a suitable capability using semantic matching and explicit preferences.</summary>
/// <param name="matcher">The supplied semantic matching dependency.</param>
public sealed class AgentRouting(ICapabilityMatcher matcher)
{
    /// <summary>Routes an intent using only the actual offered capabilities.</summary>
    /// <param name="intent">The recognized intent bound to its validated input.</param>
    /// <param name="capabilities">Actual offered capability instances; empty is valid.</param>
    /// <param name="preferredCapabilityIds">Explicit ordered, unique preferences among suitable matches.</param>
    /// <param name="cancellationToken">Cancellation request for routing.</param>
    /// <returns>Selected route, required selection, no suitable route, technical failure, or cancellation.</returns>
    /// <remarks>A selected route preserves the intent and concrete offered capability identity. No execution is authorized here.</remarks>
    public async Task<AgentRoutingResult> RouteAsync(
        IntentRecognized intent, IReadOnlyList<OfferedCapability> capabilities,
        IReadOnlyList<string> preferredCapabilityIds, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return new RoutingCancelled();

        try
        {
            // Validate and capture the actual offer once, before the semantic boundary.
            var snapshot = Array.AsReadOnly(capabilities.ToArray());
            var preferences = preferredCapabilityIds.ToArray();
            var offered = new Dictionary<string, OfferedCapability>(StringComparer.Ordinal);
            foreach (var capability in snapshot)
            {
                if (capability is null || !ValidId(capability.Id) ||
                    string.IsNullOrWhiteSpace(capability.Description) ||
                    !Enum.IsDefined(capability.ExecutionPolicy) ||
                    !offered.TryAdd(capability.Id, capability))
                    return new RoutingFailed();
            }
            var preferenceSet = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in preferences)
                if (!ValidId(id) || !preferenceSet.Add(id))
                    return new RoutingFailed();

            if (cancellationToken.IsCancellationRequested)
                return new RoutingCancelled();
            if (snapshot.Count == 0)
                return new NoSuitableRoute(intent);

            var match = await matcher.MatchAsync(intent.Goal, snapshot, cancellationToken);
            if (cancellationToken.IsCancellationRequested)
                return new RoutingCancelled();

            return match switch
            {
                CapabilitiesMatched matched => Bind(intent, offered, preferences, matched.Ids),
                CapabilityMatchFailed => new RoutingFailed(),
                CapabilityMatchCancelled => new RoutingCancelled()
            };
        }
        catch (OperationCanceledException)
        {
            return new RoutingCancelled();
        }
        catch (Exception)
        {
            return new RoutingFailed();
        }
    }

    private static bool ValidId(string? id) =>
        !string.IsNullOrWhiteSpace(id) && string.Equals(id, id.Trim(), StringComparison.Ordinal);

    private static AgentRoutingResult Bind(
        IntentRecognized intent, Dictionary<string, OfferedCapability> offered,
        string[] preferences, IReadOnlyList<string> ids)
    {
        var matches = new Dictionary<string, OfferedCapability>(StringComparer.Ordinal);
        foreach (var id in ids)
            if (!ValidId(id) || !offered.TryGetValue(id, out var capability) || !matches.TryAdd(id, capability))
                return new RoutingFailed();

        if (matches.Count == 0)
            return new NoSuitableRoute(intent);
        if (matches.Count == 1)
            return new RouteSelected(intent, matches.Values.Single());

        foreach (var id in preferences)
            if (matches.TryGetValue(id, out var preferred))
                return new RouteSelected(intent, preferred);

        return new RouteSelectionRequired(intent,
            Array.AsReadOnly(matches.Values.OrderBy(c => c.Id, StringComparer.Ordinal).ToArray()));
    }
}
