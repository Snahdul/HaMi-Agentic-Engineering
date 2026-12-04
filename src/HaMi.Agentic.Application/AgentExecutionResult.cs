namespace HaMi.Agentic.Application;

public union AgentExecutionResult(
    AgentExecutionCompleted,
    AgentExecutionNotAuthorized,
    InvalidAgentExecutionResponse,
    AgentExecutionFailed,
    AgentExecutionCancelled);

public sealed record AgentExecutionCompleted(string Text);
public sealed record AgentExecutionNotAuthorized;
public sealed record InvalidAgentExecutionResponse;
public sealed record AgentExecutionFailed;
public sealed record AgentExecutionCancelled;
