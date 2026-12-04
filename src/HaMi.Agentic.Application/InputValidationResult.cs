namespace HaMi.Agentic.Application;

public union InputValidationResult(
    ValidatedInput,
    MissingInput,
    BlankInput);

public sealed record MissingInput;
public sealed record BlankInput;
