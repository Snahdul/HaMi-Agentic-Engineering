namespace HaMi.Agentic.Application;

public union InputReceiveResult(
    TextReceived,
    InvalidInput,
    ReadFailed,
    InputLimitExceeded,
    InputCancelled);

public sealed record TextReceived(string Text);

public sealed record InvalidInput;

public sealed record ReadFailed;

public sealed record InputLimitExceeded;

public sealed record InputCancelled;
