namespace HaMi.Agentic;

/// <summary>Nonempty, trimmed textual input ready for intent recognition.</summary>
/// <remarks>Validation establishes textual suitability, not the meaning or authorization of the request.</remarks>
public sealed class ValidatedInput
{
    private ValidatedInput(string text) => Text = text;

    /// <summary>Gets the trimmed, nonempty text.</summary>
    public string Text { get; }

    /// <summary>Trims received text and checks whether any content remains.</summary>
    /// <param name="input">The non-null received input.</param>
    /// <returns>A validated input or <see cref="BlankInput"/>; no semantic interpretation is performed.</returns>
    public static InputValidationResult Create(InputReceived input)
    {
        var text = input.Text.Trim();
        return text.Length == 0 ? new BlankInput() : new ValidatedInput(text);
    }
}
