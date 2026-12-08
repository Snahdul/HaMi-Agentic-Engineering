namespace HaMi.Agentic;
public enum ExecutionPolicy { CapabilityBound = 0, ModelEnabled = 1 }
public sealed record OfferedCapability(string Id, string Description, ExecutionPolicy ExecutionPolicy);
public union AgentRoutingResult(RouteSelected, RouteSelectionRequired, NoSuitableRoute, RoutingFailed, RoutingCancelled);
public sealed class RouteSelected
{
    internal RouteSelected(IntentRecognized intent, OfferedCapability capability) { Intent = intent; Capability = capability; }
    public IntentRecognized Intent { get; }
    public OfferedCapability Capability { get; }
}
public sealed class RouteSelectionRequired
{
    internal RouteSelectionRequired(IntentRecognized intent, IReadOnlyList<OfferedCapability> capabilities) { Intent = intent; Capabilities = capabilities; }
    public IntentRecognized Intent { get; }
    public IReadOnlyList<OfferedCapability> Capabilities { get; }
}
public sealed class NoSuitableRoute
{
    internal NoSuitableRoute(IntentRecognized intent) { Intent = intent; }
    public IntentRecognized Intent { get; }
}
public sealed class RoutingFailed;
public sealed class RoutingCancelled;
public union CapabilityMatchResult(CapabilitiesMatched, CapabilityMatchFailed, CapabilityMatchCancelled);
public sealed record CapabilitiesMatched(IReadOnlyList<string> Ids);
public sealed class CapabilityMatchFailed;
public sealed class CapabilityMatchCancelled;
public interface ICapabilityMatcher
{
    Task<CapabilityMatchResult> MatchAsync(string goal, IReadOnlyList<OfferedCapability> capabilities, CancellationToken cancellationToken = default);
}
public sealed class AgentRouting(ICapabilityMatcher matcher)
{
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
