namespace HaMi.Agentic.Maf;

/// <summary>Technical context provision alternatives.</summary>
public union ContextProvisionResult(ContextProvided, ContextProvisionFailed, ContextProvisionCancelled);

/// <summary>Immutable text snapshot, including explicitly empty text.</summary>
public sealed class ContextProvided
{
    private ContextProvided(string text) => Text = text;

    /// <summary>Unmodified snapshot text.</summary>
    public string Text { get; }

    /// <summary>Constructs a present snapshot or reports a missing value.</summary>
    public static ContextProvisionResult Create(string? text) =>
        text is null ? new ContextProvisionFailed() : new ContextProvided(text);
}

/// <summary>Required context could not be provided.</summary>
public sealed class ContextProvisionFailed;

/// <summary>Context provision was explicitly cancelled.</summary>
public sealed class ContextProvisionCancelled;
