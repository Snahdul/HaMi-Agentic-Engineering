using System.Text.Json;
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
    // The concrete scope is captured by trusted composition, not by a model or a request.
    private readonly Func<IntentRecognized, CancellationToken, Task<ContextProvisionResult>>? provideContext;

    /// <summary>Composes an executor that requires authorized context before native execution.</summary>
    /// <typeparam name="TScope">The trusted concrete scope type.</typeparam>
    /// <param name="capability">The bound capability.</param>
    /// <param name="client">The authorized native client.</param>
    /// <param name="project">The primary output projection.</param>
    /// <param name="scope">The immutable concrete scope.</param>
    /// <param name="provide">The authorized context operation.</param>
    /// <param name="function">The optional native function.</param>
    /// <param name="permitsArguments">The permitted argument predicate.</param>
    /// <param name="observeViolation">The violation observer.</param>
    /// <param name="maximumModelRequests">The model request budget.</param>
    /// <param name="maximumFunctionCalls">The function call budget.</param>
    /// <remarks>The trusted host must bind the exact executor and immutable scope in its permission decision. The provider owns enforcement of its actual access scope.</remarks>
    public static MafAgentExecution<T> CreateWithContext<TScope>(
        OfferedCapability capability, IChatClient client, Func<ChatMessage, T?> project,
        TScope scope, Func<TScope, IntentRecognized, CancellationToken, Task<ContextProvisionResult>> provide,
        AIFunction? function = null, Func<AIFunctionArguments, bool>? permitsArguments = null,
        Action<string>? observeViolation = null, int maximumModelRequests = 1, int maximumFunctionCalls = 0)
        where TScope : notnull
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(provide);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumModelRequests, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumFunctionCalls);
        return new(capability, client, project, function, permitsArguments, observeViolation,
            maximumModelRequests, maximumFunctionCalls, (intent, token) => provide(scope, intent, token));
    }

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
        : this(capability, client, project, function, permitsArguments, observeViolation, maximumModelRequests,
            maximumFunctionCalls, null)
    {
    }

    private MafAgentExecution(OfferedCapability capability, IChatClient client, Func<ChatMessage, T?> project,
        AIFunction? function, Func<AIFunctionArguments, bool>? permitsArguments, Action<string>? observeViolation,
        int maximumModelRequests, int maximumFunctionCalls,
        Func<IntentRecognized, CancellationToken, Task<ContextProvisionResult>>? provideContext)
    {
        Capability = capability;
        this.project = project;
        this.provideContext = provideContext;
        // These limits belong to this particular composition, not the general port.
        var offeredFunction = maximumFunctionCalls > 0 && maximumModelRequests > 1 && permitsArguments is not null
            ? function : null;
        var guard = new GuardedClient(client, active, offeredFunction, maximumModelRequests, maximumFunctionCalls, observeViolation,
            contextual: provideContext is not null);
        var invoking = new FunctionInvokingChatClient(guard)
        {
            AllowConcurrentInvocation = false,
            MaximumIterationsPerRequest = Math.Max(1, maximumModelRequests),
            TerminateOnUnknownCalls = true
        };
        invoking.FunctionInvoker = async (context, token) =>
        {
            var state = active.Value;
            if (state is null)
            {
                context.Terminate = true;
                return null;
            }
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
                if (provideContext is not null && (state.Context is null || !state.Context.PermitsCall(context.CallContent)))
                {
                    guard.Fail(state, "Function request is not bound to the current context run");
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
                else
                    state.Context?.RecordResult(context.CallContent, result);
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
        RunState? run = null;
        try
        {
            if (authorization is null || !ReferenceEquals(authorization.Executor, this) ||
                !ReferenceEquals(authorization.Route.Capability, Capability))
                return cancellationToken.IsCancellationRequested ? new ExecutionCancelled() : new ExecutionFailed();

            var state = run = new RunState(cancellationToken);
            active.Value = state;
            var intent = authorization.Route.Intent;
            if (cancellationToken.IsCancellationRequested)
                return new ExecutionCancelled();

            // Pending is not ready. No acquisition or native run is initiated without the bound grant.
            if (provideContext is not null)
            {
                var provision = await provideContext(intent, cancellationToken);
                if (cancellationToken.IsCancellationRequested)
                    return new ExecutionCancelled();
                if (provision.Value is null)
                    return new ExecutionFailed();

                switch (provision)
                {
                    case ContextProvided provided:
                        state.Context = new ContextRun(intent.Input.Text, provided);
                        break;
                    case ContextProvisionFailed:
                        return new ExecutionFailed();
                    case ContextProvisionCancelled:
                        return new ExecutionCancelled();
                }
            }

            if (cancellationToken.IsCancellationRequested)
                return new ExecutionCancelled();
            var response = provideContext is not null
                ? await agent.RunAsync((state.Context ?? throw new InvalidOperationException("Context is not ready."))
                    .CreateInput(), cancellationToken: cancellationToken)
                : await agent.RunAsync(intent.Input.Text, cancellationToken: cancellationToken);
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
            // Invalidate any inherited run context as well as restoring the caller's AsyncLocal.
            if (run is not null)
                run.Context = null;
            active.Value = previous;
        }
    }

    private sealed class RunState(CancellationToken token)
    {
        public CancellationToken Token { get; } = token;
        public int ModelRequests { get; set; }
        public int FunctionAttempts { get; set; }
        public bool Failed { get; set; }
        public ContextRun? Context { get; set; }
    }

    // Run-owned expected projection. Snapshot and native tool transcript are observed
    // independently of subsequent client requests; request contents never define their own expectation.
    private sealed class ContextRun(string original, ContextProvided snapshot)
    {
        private readonly List<MessageStamp> transcript = [];
        private ContentStamp? pendingCall;

        public ChatMessage[] CreateInput() => snapshot.Text.Length == 0
            ? [new(ChatRole.User, original)]
            : [new(ChatRole.User, original), new(ChatRole.User, snapshot.Text)];

        public bool Matches(ChatMessage[] messages)
        {
            var input = CreateInput();
            if (pendingCall is not null || messages.Length != input.Length + transcript.Count)
                return false;
            for (int i = 0; i < input.Length; i++)
                if (!MessageStamp.Capture(input[i]).Matches(messages[i]))
                    return false;
            for (int i = 0; i < transcript.Count; i++)
                if (!transcript[i].Matches(messages[input.Length + i]))
                    return false;
            return true;
        }

        public bool RecordCall(ChatResponse response, FunctionCallContent call)
        {
            if (pendingCall is not null || response.Messages.Any(m => m.Role != ChatRole.Assistant ||
                m.Contents.Any(c => c.GetType() != typeof(TextContent) && c.GetType() != typeof(FunctionCallContent))))
                return false;
            // Accept only the actual permitted model response as native continuation history.
            transcript.AddRange(response.Messages.Select(MessageStamp.Capture));
            pendingCall = ContentStamp.Capture(call);
            return true;
        }

        public bool PermitsCall(FunctionCallContent call) =>
            pendingCall is { } expected && expected.Matches(ContentStamp.Capture(call));

        public void RecordResult(FunctionCallContent call, object? result)
        {
            if (!PermitsCall(call))
                throw new InvalidOperationException("The tool result has no matching authorized call.");
            transcript.Add(MessageStamp.Capture(new ChatMessage(ChatRole.Tool,
                [new FunctionResultContent(call.CallId, result)])));
            pendingCall = null;
        }
    }

    private sealed record MessageStamp(ChatRole Role, ContentStamp[] Contents)
    {
        public static MessageStamp Capture(ChatMessage message) =>
            new(message.Role, message.Contents.Select(ContentStamp.Capture).ToArray());

        public bool Matches(ChatMessage message) =>
            Role == message.Role && Contents.Length == message.Contents.Count &&
            Contents.Zip(message.Contents).All(pair => pair.First.Matches(ContentStamp.Capture(pair.Second)));
    }

    // Only the supported native content kinds are admitted. Capture values (not SDK object
    // references), so later mutation or an unknown content cannot silently change the expectation.
    private sealed record ContentStamp(Type Kind, string? Text, string? CallId, string? Name, JsonElement? Payload)
    {
        public static ContentStamp Capture(AIContent content) => content switch
        {
            TextContent text when content.GetType() == typeof(TextContent) =>
                new(typeof(TextContent), text.Text, null, null, null),
            FunctionCallContent call when content.GetType() == typeof(FunctionCallContent) && call.Exception is null =>
                new(typeof(FunctionCallContent), null, call.CallId, call.Name, JsonSerializer.SerializeToElement(call.Arguments)),
            FunctionResultContent result when content.GetType() == typeof(FunctionResultContent) && result.Exception is null =>
                new(typeof(FunctionResultContent), null, result.CallId, null, JsonSerializer.SerializeToElement(result.Result)),
            _ => throw new InvalidOperationException("Unsupported native projection content.")
        };

        public bool Matches(ContentStamp other) => Kind == other.Kind && Text == other.Text &&
            CallId == other.CallId && Name == other.Name &&
            (Payload is { } one && other.Payload is { } two
                ? JsonElement.DeepEquals(one, two)
                : Payload is null && other.Payload is null);
    }

    // Inspect untrusted provider output before native automatic invocation.
    // The native invoker above separately checks the actual function instance.
    private sealed class GuardedClient(IChatClient inner, AsyncLocal<RunState?> active,
        AIFunction? function, int maximumModelRequests, int maximumFunctionCalls, Action<string>? observeViolation, bool declarative = false, bool contextual = false) : DelegatingChatClient(inner)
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
            if (!declarative && !contextual)
                return base.GetStreamingResponseAsync(messages, options, cancellationToken);
            if (active.Value is { } state)
                Fail(state, contextual ? "Streaming is outside the context execution contract" :
                    "Streaming is outside the declarative execution contract");
            return BlockedStream();
        }

        private static async IAsyncEnumerable<ChatResponseUpdate> BlockedStream()
        {
            await Task.CompletedTask;
            yield return new ChatResponseUpdate { FinishReason = ChatFinishReason.Length };
        }

        public override object? GetService(Type serviceType, object? serviceKey = null) =>
            declarative || contextual ? (serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null) :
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
            if (contextual)
            {
                // Materialize once, then pass the very sequence that was checked. Native
                // iteration cannot substitute a second enumeration after this boundary.
                bool validProjection;
                try
                {
                    var projection = messages.ToArray();
                    var validTools = function is null
                        ? options?.ToolMode == ChatToolMode.None && (options.Tools?.Count ?? 0) == 0
                        : options?.ToolMode == ChatToolMode.Auto && options.Tools?.Count == 1 &&
                            ReferenceEquals(options.Tools[0], function);
                    // The complete transcript is run-owned; no external conversation or resumed/background response.
                    validProjection = state.Context is { } context && context.Matches(projection) && validTools &&
                        string.IsNullOrEmpty(options?.Instructions) && string.IsNullOrEmpty(options?.ModelId) &&
                        options?.ConversationId is null && options?.ContinuationToken is null &&
                        options?.AllowBackgroundResponses is not true;
                    messages = projection;
                }
                catch (Exception)
                {
                    Fail(state, "Context projection could not be verified");
                    return Blocked();
                }
                if (!validProjection)
                {
                    Fail(state, "Missing or invalid authorized context projection");
                    return Blocked();
                }
                // Observe cancellation after materialization/projection validation,
                // immediately before the actual provider effect.
                if (state.Token.IsCancellationRequested || cancellationToken.IsCancellationRequested)
                    return Blocked();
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
            if (contextual && response.FinishReason == ChatFinishReason.ToolCalls)
            {
                bool validContinuation;
                try
                {
                    validContinuation = calls.Length == 1 && state.Context is { } context &&
                        context.RecordCall(response, calls[0]);
                }
                catch (Exception)
                {
                    Fail(state, "Native tool continuation could not be verified");
                    return Blocked();
                }
                if (!validContinuation)
                {
                    Fail(state, "Unbound native tool continuation");
                    return Blocked();
                }
            }
            return response;
        }
    }
}
