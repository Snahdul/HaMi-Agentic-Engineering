using Microsoft.Extensions.DependencyInjection;

namespace HaMi.Agentic.Application;

public static class AgenticApplication
{
    /// <summary>
    /// Receives and validates text, then prepares processing and returns its observable outcome.
    /// </summary>
    /// <remarks>
    /// Requires a stable service collection. Reception follows InputReceiver's ownership
    /// and cancellation contract. No agent is resolved or executed.
    /// </remarks>
    public static async Task<ApplicationResult> ExecuteAsync(
        TextReader? input,
        int maxCharacters,
        IServiceCollection services,
        CancellationToken cancellationToken)
    {
        var received = await new InputReceiver().ReceiveAsync(
            input, maxCharacters, cancellationToken).ConfigureAwait(false);

        return received switch
        {
            TextReceived text => Validate(text, services),
            InvalidInput invalid => invalid,
            ReadFailed failed => failed,
            InputLimitExceeded exceeded => exceeded,
            InputCancelled cancelled => cancelled
        };
    }

    private static ApplicationResult Validate(TextReceived input, IServiceCollection services)
    {
        return ValidatedInput.Create(input) switch
        {
            ValidatedInput validated => Prepare(validated, services),
            MissingInput missing => missing,
            BlankInput blank => blank
        };
    }

    private static ApplicationResult Prepare(ValidatedInput input, IServiceCollection services)
    {
        return ProcessingPreparation.Prepare(input, services) switch
        {
            NoAgentsConfigured none => none,
            AgentSelectionRequired required => required
        };
    }
}
