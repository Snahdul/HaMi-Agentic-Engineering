namespace HaMi.Agentic.Application;

public sealed class ValidatedInput
{
    public string Text { get; }

    private ValidatedInput(string text)
    {
        Text = text;
    }

    /// <summary>
    /// Creates an immutable, non-blank input with surrounding whitespace removed.
    /// </summary>
    /// <remarks>
    /// Missing and blank inputs are explicit results. Interior text and the
    /// original received input remain unchanged.
    /// </remarks>
    public static InputValidationResult Create(TextReceived? input)
    {
        var text = input?.Text;
        if (text is null)
        {
            return new MissingInput();
        }

        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return new BlankInput();
        }

        return new ValidatedInput(trimmed);
    }
}
