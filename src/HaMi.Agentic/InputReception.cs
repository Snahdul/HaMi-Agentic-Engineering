namespace HaMi.Agentic;

public static class InputReception
{
    public static InputReceptionResult Receive(string? input)
    {
        if (input is null)
            return new InputMissing();

        return new InputReceived(input);
    }
}
