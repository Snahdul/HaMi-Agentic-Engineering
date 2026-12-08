namespace HaMi.Agentic;

/// <summary>The outcome of receiving one textual input: supplied text or missing input.</summary>
public union InputReceptionResult(InputReceived, InputMissing);

/// <summary>Text received unchanged, not yet validated.</summary>
public sealed class InputReceived
{
    /// <summary>Represents supplied text without modifying it.</summary>
    /// <param name="text">Non-null original text; empty and whitespace-only text are permitted.</param>
    public InputReceived(string text) => Text = text;

    /// <summary>Gets the original, unnormalized text.</summary>
    public string Text { get; }
}

/// <summary>No textual input was supplied.</summary>
public sealed class InputMissing;
