namespace HaMi.Agentic;

public interface IIntentRecognition
{
    Task<IntentRecognitionResult> RecognizeAsync(ValidatedInput input, CancellationToken cancellationToken = default);
}
