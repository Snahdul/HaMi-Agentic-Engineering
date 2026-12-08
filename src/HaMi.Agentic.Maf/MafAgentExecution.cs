using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace HaMi.Agentic.Maf;

// The trusted composition supplies the concrete client, output projection and
// optional single-function scope of this executor. None is supplied by the model.
/// <summary>Executes a specifically authorized capability using a native MAF agent and a bounded model/function scope.</summary>
/// <typeparam name="T">The projected primary output type.</typeparam>
/// <remarks>The trusted composition supplies the client, projection, optional function and limits. Model output does not extend that scope.</remarks>
public sealed class MafAgentExecution<T> : IAgentExecution<T> where T : notnull
{
    private readonly AIAgent agent;
    private readonly Func<ChatMessage, T?> project;
    private readonly AsyncLocal<RunState?> active = new();

    /// <summary>Composes a native agent with pre-invocation protection and output projection.</summary>
    /// <param name="capability">The stable capability instance bound to this executor.</param>
    /// <param name="client">The model client authorized by trusted composition for this execution.</param>
    /// <param name="project">Projects the final assistant message to the primary output; null output is a failure.</param>
    /// <param name="function">The optional single permitted native function.</param>
    /// <param name="permitsArguments">The trusted predicate for concrete function arguments; without it the function is not offered.</param>
    /// <param name="observeViolation">Optional observer of detected execution violations.</param>
    /// <param name="maximumModelRequests">Maximum model requests per execution attempt.</param>
    /// <param name="maximumFunctionCalls">Maximum function invocation attempts; zero disables function offering.</param>
    /// <remarks>A function is offered only when supplied with an argument predicate and sufficient request and invocation budgets.</remarks>
    public MafAgentExecution(OfferedCapability capability, IChatClient client, Func<ChatMessage, T?> project,
        AIFunction? function = null, Func<AIFunctionArguments, bool>? permitsArguments = null,
        Action<string>? observeViolation = null, int maximumModelRequests = 1, int maximumFunctionCalls = 0)
    {
        Capability = capability;
        this.project = project;
        // These limits belong to this particular composition, not the general port.
        var offeredFunction = maximumFunctionCalls > 0 && maximumModelRequests > 1 && permitsArguments is not null
            ? function : null;
        var guard = new GuardedClient(client, active, offeredFunction, maximumModelRequests, maximumFunctionCalls, observeViolation);
        var invoking = new FunctionInvokingChatClient(guard)
        {
            AllowConcurrentInvocation = false,
            MaximumIterationsPerRequest = Math.Max(1, maximumModelRequests),
            TerminateOnUnknownCalls = true
        };
        invoking.FunctionInvoker = async (context, token) =>
        {
            var state = active.Value!;
            if (state.Failed || !ReferenceEquals(context.Function, offeredFunction) ||
                state.FunctionAttempts >= maximumFunctionCalls ||
                state.ModelRequests >= maximumModelRequests || context.FunctionCount != 1)
            {
                guard.Fail(state, "Unpermitted function invocation");
                context.Terminate = true;
                return null;
            }

            try
            {
                if (state.Token.IsCancellationRequested || token.IsCancellationRequested)
                {
                    context.Terminate = true;
                    return null;
                }
                if (permitsArguments is null || !permitsArguments(context.Arguments))
                {
                    guard.Fail(state, "Unpermitted function arguments");
                    context.Terminate = true;
                    return null;
                }
                if (state.Token.IsCancellationRequested || token.IsCancellationRequested)
                {
                    context.Terminate = true;
                    return null;
                }
                state.FunctionAttempts++;
                var result = await context.Function.InvokeAsync(context.Arguments, token);
                if (state.Token.IsCancellationRequested || token.IsCancellationRequested)
                    context.Terminate = true;
                return result;
            }
            catch (Exception)
            {
                guard.Fail(state, "Function invocation failed");
                context.Terminate = true;
                return null;
            }
        };
        agent = new ChatClientAgent(invoking, new ChatClientAgentOptions
        {
            UseProvidedChatClientAsIs = true,
            ChatOptions = new ChatOptions
            {
                Tools = offeredFunction is null ? [] : [offeredFunction],
                ToolMode = offeredFunction is null ? ChatToolMode.None : ChatToolMode.Auto
            }
        });
    }

    /// <inheritdoc/>
    public OfferedCapability Capability { get; }

    /// <inheritdoc/>
    /// <remarks>Uses the grant's original validated text. Verifies the exact executor/capability binding before the native run and accepts only a regular final assistant response with a valid projection.</remarks>
    public async Task<ExecutionResult<T>> ExecuteAsync(ExecutionGranted<T> authorization, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return new ExecutionCancelled();

        var previous = active.Value;
        try
        {
            if (!ReferenceEquals(authorization.Executor, this) ||
                !ReferenceEquals(authorization.Route.Capability, Capability))
                return cancellationToken.IsCancellationRequested ? new ExecutionCancelled() : new ExecutionFailed();

            var state = new RunState(cancellationToken);
            active.Value = state;
            var response = await agent.RunAsync(authorization.Route.Intent.Input.Text, cancellationToken: cancellationToken);
            if (cancellationToken.IsCancellationRequested)
                return new ExecutionCancelled();

            ExecutionResult<T> result = !state.Failed && response.FinishReason == ChatFinishReason.Stop &&
                response.Messages.LastOrDefault() is { Role: var role } final && role == ChatRole.Assistant
                ? ExecutionCompleted<T>.Create(project(final))
                : new ExecutionFailed();
            // The final token observation is the result acceptance boundary.
            return cancellationToken.IsCancellationRequested ? new ExecutionCancelled() : result;
        }
        catch (Exception)
        {
            return cancellationToken.IsCancellationRequested
                ? new ExecutionCancelled()
                : new ExecutionFailed();
        }
        finally
        {
            active.Value = previous;
        }
    }

    private sealed class RunState(CancellationToken token)
    {
        public CancellationToken Token { get; } = token;
        public int ModelRequests { get; set; }
        public int FunctionAttempts { get; set; }
        public bool Failed { get; set; }
    }

    // Inspect untrusted provider output before native automatic invocation.
    // The native invoker above separately checks the actual function instance.
    private sealed class GuardedClient(IChatClient inner, AsyncLocal<RunState?> active,
        AIFunction? function, int maximumModelRequests, int maximumFunctionCalls, Action<string>? observeViolation) : DelegatingChatClient(inner)
    {
        private static ChatResponse Blocked() =>
            new(new ChatMessage(ChatRole.Assistant, "")) { FinishReason = ChatFinishReason.Length };

        public void Fail(RunState state, string reason)
        {
            state.Failed = true;
            observeViolation?.Invoke(reason);
        }

        public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            var state = active.Value!;
            if (state.Failed || state.Token.IsCancellationRequested || cancellationToken.IsCancellationRequested)
                return Blocked();
            if (state.ModelRequests >= maximumModelRequests)
            {
                Fail(state, "Model request limit exceeded");
                return Blocked();
            }

            state.ModelRequests++;
            var response = await base.GetResponseAsync(messages, options, cancellationToken);
            var calls = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToArray();
            if (calls.Length != 0 &&
                (function is null || calls.Length != 1 || state.ModelRequests >= maximumModelRequests ||
                 state.FunctionAttempts >= maximumFunctionCalls ||
                 response.FinishReason != ChatFinishReason.ToolCalls ||
                 calls[0].Exception is not null || calls[0].Name != function.Name))
            {
                Fail(state, "Unpermitted function request");
                return Blocked();
            }
            if (state.Token.IsCancellationRequested || cancellationToken.IsCancellationRequested)
                return Blocked();
            return response;
        }
    }
}
