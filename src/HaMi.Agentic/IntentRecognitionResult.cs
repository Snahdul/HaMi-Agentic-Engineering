namespace HaMi.Agentic;

public union IntentRecognitionResult(IntentRecognized, IntentUnclear, IntentRecognitionFailed, IntentRecognitionCancelled);

public sealed class IntentRecognized
{
    private IntentRecognized(ValidatedInput input, string goal)
    {
        Input = input;
        Goal = goal;
    }

    public ValidatedInput Input { get; }
    public string Goal { get; }

    public static IntentRecognitionResult Create(ValidatedInput input, string? goal) =>
        string.IsNullOrWhiteSpace(goal)
            ? new IntentRecognitionFailed()
            : new IntentRecognized(input, goal.Trim());
}

public sealed class IntentUnclear;
public sealed class IntentRecognitionFailed;
public sealed class IntentRecognitionCancelled;
