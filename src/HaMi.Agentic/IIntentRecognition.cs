namespace HaMi.Agentic;

/// <summary>Determines the user's intended goal from validated textual input.</summary>
/// <remarks>Recognizing a goal neither selects a capability nor authorizes its execution.</remarks>
public interface IIntentRecognition
{
    /// <summary>Attempts to identify the intended goal without adding unsupported requirements.</summary>
    /// <param name="input">The validated input to which a recognized goal must remain bound.</param>
    /// <param name="cancellationToken">Cancellation request for this recognition operation.</param>
    /// <returns>Recognized intent, unclear intent, technical failure, or cancellation.</returns>
    Task<IntentRecognitionResult> RecognizeAsync(ValidatedInput input, CancellationToken cancellationToken = default);
}
