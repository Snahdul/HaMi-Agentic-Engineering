using Microsoft.Agents.AI;
using Microsoft.Agents.ObjectModel;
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

    private MafAgentExecution(OfferedCapability capability, Func<ChatMessage, T?> project,
        AIAgent agent, AsyncLocal<RunState?> active)
    {
        Capability = capability;
        this.project = project;
        this.agent = agent;
        this.active = active;
    }

    // MAF owns native agent construction from already validated metadata. Only our existing guarded,
    // tool-free client is supplied; neither YAML nor the factory grants rights.
    internal static async Task<AgentCompositionResult<T>> ComposePromptAsync(
        string instructions, OfferedCapability capability, IChatClient client,
        Func<ChatMessage, T?> project, CancellationToken token)
    {
        if (token.IsCancellationRequested)
            return new AgentCompositionCancelled();
        var active = new AsyncLocal<RunState?>();
        var guard = new GuardedClient(client, active, null, 1, 0, null, declarative: true);
        try
        {
            var factory = new ChatClientPromptAgentFactory(guard);
            var metadata = new GptComponentMetadata.Builder
            {
                Name = capability.Id,
                Description = capability.Description,
                Instructions = TemplateLine.Parse(instructions)
            }.Build();
            var agent = await factory.CreateAsync(metadata, token);
            if (token.IsCancellationRequested)
                return new AgentCompositionCancelled();
            if (agent is null || agent.Name != capability.Id || agent.Description != capability.Description)
                return new AgentCompositionFailed("native-agent", "");
            return AgentCompositionCompleted<T>.Create([new MafAgentExecution<T>(capability, project, agent, active)]);
        }
        catch (Exception)
        {
            return token.IsCancellationRequested ? new AgentCompositionCancelled() : new AgentCompositionFailed("native-agent", "");
        }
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
        AIFunction? function, int maximumModelRequests, int maximumFunctionCalls, Action<string>? observeViolation, bool declarative = false) : DelegatingChatClient(inner)
    {
        private static ChatResponse Blocked() =>
            new(new ChatMessage(ChatRole.Assistant, "")) { FinishReason = ChatFinishReason.Length };

        public void Fail(RunState state, string reason)
        {
            state.Failed = true;
            observeViolation?.Invoke(reason);
        }

        public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            if (!declarative)
                return base.GetStreamingResponseAsync(messages, options, cancellationToken);
            if (active.Value is { } state)
                Fail(state, "Streaming is outside the declarative execution contract");
            return BlockedStream();
        }

        private static async IAsyncEnumerable<ChatResponseUpdate> BlockedStream()
        {
            await Task.CompletedTask;
            yield return new ChatResponseUpdate { FinishReason = ChatFinishReason.Length };
        }

        public override object? GetService(Type serviceType, object? serviceKey = null) =>
            declarative ? (serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null) :
                base.GetService(serviceType, serviceKey);

        public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            var state = active.Value;
            if (state is null || state.Failed || state.Token.IsCancellationRequested || cancellationToken.IsCancellationRequested)
                return Blocked();
            if (declarative && (options?.Tools?.Count > 0 || !string.IsNullOrEmpty(options?.ModelId)))
            {
                Fail(state, "Declarative definition attempted to change technical scope");
                return Blocked();
            }
            if (state.ModelRequests >= maximumModelRequests)
            {
                Fail(state, "Model request limit exceeded");
                return Blocked();
            }

            if (declarative)
            {
                // Do not rely on the provider's or the native factory's default ToolMode.
                options = options?.Clone() ?? new ChatOptions();
                options.Tools = [];
                options.ToolMode = ChatToolMode.None;
            }
            state.ModelRequests++;
            var response = await base.GetResponseAsync(messages, options, cancellationToken);
            var calls = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToArray();
            if (declarative && response.FinishReason == ChatFinishReason.ToolCalls)
            {
                Fail(state, "Unpermitted declarative function request");
                return Blocked();
            }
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
