namespace HaMi.Agentic;

/// <summary>The outcome of intent recognition, distinct from routing and execution.</summary>
public union IntentRecognitionResult(IntentRecognized, IntentUnclear, IntentRecognitionFailed, IntentRecognitionCancelled);

/// <summary>A recognized nonblank goal bound to its validated input.</summary>
/// <remarks>Construction guarantees textual goal suitability, not semantic correctness.</remarks>
public sealed class IntentRecognized
{
    private IntentRecognized(ValidatedInput input, string goal)
    {
        Input = input;
        Goal = goal;
    }

    /// <summary>Gets the original validated input instance.</summary>
    public ValidatedInput Input { get; }
    /// <summary>Gets the nonempty, trimmed description of the recognized goal.</summary>
    public string Goal { get; }

    /// <summary>Creates a recognized intent from a nonblank goal.</summary>
    /// <param name="input">The validated input from which the goal was recognized.</param>
    /// <param name="goal">The proposed goal description.</param>
    /// <returns>A recognized intent, or <see cref="IntentRecognitionFailed"/> when the goal is missing or blank.</returns>
    public static IntentRecognitionResult Create(ValidatedInput input, string? goal) =>
        string.IsNullOrWhiteSpace(goal)
            ? new IntentRecognitionFailed()
            : new IntentRecognized(input, goal.Trim());
}

/// <summary>A goal could not be determined with sufficient clarity; no route should be selected.</summary>
public sealed class IntentUnclear;
/// <summary>Recognition or conversion of its result failed technically.</summary>
public sealed class IntentRecognitionFailed;
/// <summary>The recognition operation returned a cancellation outcome.</summary>
public sealed class IntentRecognitionCancelled;
