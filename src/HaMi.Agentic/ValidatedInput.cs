namespace HaMi.Agentic;

public sealed class ValidatedInput
{
    private ValidatedInput(string text) => Text = text;

    public string Text { get; }

    public static InputValidationResult Create(InputReceived input)
    {
        var text = input.Text.Trim();
        return text.Length == 0 ? new BlankInput() : new ValidatedInput(text);
    }
}
