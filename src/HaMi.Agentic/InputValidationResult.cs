namespace HaMi.Agentic;

/// <summary>The outcome of validating received text for further processing.</summary>
public union InputValidationResult(ValidatedInput, BlankInput);

/// <summary>The received text is empty after trimming.</summary>
public sealed class BlankInput;
