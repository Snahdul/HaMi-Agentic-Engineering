namespace HaMi.Agentic.Application;

public sealed class InputReceiver
{
    public string Receive(TextReader input)
    {
        return input.ReadToEnd();
    }
}
