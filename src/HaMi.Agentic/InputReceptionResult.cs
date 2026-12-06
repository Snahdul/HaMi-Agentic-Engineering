namespace HaMi.Agentic;

public union InputReceptionResult(InputReceived, InputMissing);

public sealed class InputReceived
{
    public InputReceived(string text) => Text = text;

    public string Text { get; }
}

public sealed class InputMissing;
