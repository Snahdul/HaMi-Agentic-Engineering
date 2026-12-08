namespace HaMi.Agentic;

/// <summary>Receives one delimited textual input without interpreting or normalizing it.</summary>
public static class InputReception
{
    /// <summary>Distinguishes a missing input from supplied text.</summary>
    /// <param name="input">The supplied text, or null when no input was supplied.</param>
    /// <returns><see cref="InputMissing"/> for null; otherwise <see cref="InputReceived"/> with the original text, including blanks.</returns>
    public static InputReceptionResult Receive(string? input)
    {
        if (input is null)
            return new InputMissing();

        return new InputReceived(input);
    }
}
