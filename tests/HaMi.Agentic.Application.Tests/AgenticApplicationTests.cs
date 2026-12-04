using HaMi.Agentic.Application;
using Microsoft.Agents.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Application.Tests;

[TestClass]
[TestCategory("Integration")]
[TestCategory("Contract")]
public sealed class AgenticApplicationTests
{
    [TestMethod]
    [TestCategory("Acceptance")]
    [Description("A received and validated input without configured agents produces NoAgentsConfigured at the application boundary.")]
    public async Task Execute_ValidInputWithoutAgents_ReturnsNoAgentsConfigured()
    {
        using var reader = new StringReader("  Hallo HaMi  ");

        var result = await AgenticApplication.ExecuteAsync(reader, 100, new ServiceCollection(), CancellationToken.None);

        Assert.AreEqual(new NoAgentsConfigured(), Match(result));
        Assert.AreEqual(-1, reader.Peek());
    }

    [TestMethod]
    [TestCategory("Acceptance")]
    [Description("A configured agent requires selection with the normalized input, without invoking the agent factory.")]
    public async Task Execute_ValidInputWithAgent_ReturnsAgentSelectionRequired()
    {
        using var reader = new StringReader("  Hallo  HaMi  ");
        var services = CreateRegisteredServices();

        var result = Match(await AgenticApplication.ExecuteAsync(reader, 100, services, CancellationToken.None));

        Assert.IsInstanceOfType<AgentSelectionRequired>(result);
        Assert.AreEqual("Hallo  HaMi", ((AgentSelectionRequired)result).Input.Text);
        Assert.HasCount(1, services);
    }

    [TestMethod]
    [Description("A missing input reader produces InvalidInput at the application boundary.")]
    public async Task Execute_NullReader_ReturnsInvalidInput()
    {
        var result = await AgenticApplication.ExecuteAsync(null, 100, CreateRegisteredServices(), CancellationToken.None);

        Assert.AreEqual(new InvalidInput(), Match(result));
    }

    [TestMethod]
    [Description("A negative character limit produces InvalidInput without consuming the reader.")]
    public async Task Execute_NegativeLimit_ReturnsInvalidInput()
    {
        using var reader = new StringReader("Hallo");

        var result = await AgenticApplication.ExecuteAsync(reader, -1, CreateRegisteredServices(), CancellationToken.None);

        Assert.AreEqual(new InvalidInput(), Match(result));
        Assert.AreEqual((int)'H', reader.Peek());
    }

    [TestMethod]
    [Description("Empty or whitespace-only received text produces BlankInput even when an agent is configured.")]
    [DataRow("")]
    [DataRow("  \t\r\n  ")]
    public async Task Execute_BlankInput_ReturnsBlankInput(string text)
    {
        using var reader = new StringReader(text);

        var result = await AgenticApplication.ExecuteAsync(reader, 100, CreateRegisteredServices(), CancellationToken.None);

        Assert.AreEqual(new BlankInput(), Match(result));
    }

    [TestMethod]
    [Description("Input exceeding the character limit produces InputLimitExceeded without a processing outcome.")]
    public async Task Execute_ExcessInput_ReturnsInputLimitExceeded()
    {
        using var reader = new StringReader("Hallo");

        var result = await AgenticApplication.ExecuteAsync(reader, 2, CreateRegisteredServices(), CancellationToken.None);

        Assert.AreEqual(new InputLimitExceeded(), Match(result));
    }

    [TestMethod]
    [Description("Cancellation before reception produces InputCancelled without consuming the input.")]
    public async Task Execute_Cancelled_ReturnsInputCancelled()
    {
        using var reader = new StringReader("Hallo");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var result = await AgenticApplication.ExecuteAsync(reader, 100, CreateRegisteredServices(), cancellation.Token);

        Assert.AreEqual(new InputCancelled(), Match(result));
        Assert.AreEqual((int)'H', reader.Peek());
    }

    [TestMethod]
    [Description("A reader failure is returned as ReadFailed at the application boundary.")]
    public async Task Execute_DisposedReader_ReturnsReadFailed()
    {
        var reader = new StringReader("Hallo");
        reader.Dispose();

        var result = await AgenticApplication.ExecuteAsync(reader, 100, CreateRegisteredServices(), CancellationToken.None);

        Assert.AreEqual(new ReadFailed(), Match(result));
    }

    private static IServiceCollection CreateRegisteredServices()
    {
        var services = new ServiceCollection();
        services.AddKeyedSingleton<AIAgent>("agent", (_, _) =>
            throw new AssertFailedException("Agent factory must not run."));
        return services;
    }

    private static object Match(ApplicationResult result) => result switch
    {
        InvalidInput invalid => invalid,
        ReadFailed failed => failed,
        InputLimitExceeded exceeded => exceeded,
        InputCancelled cancelled => cancelled,
        MissingInput missing => missing,
        BlankInput blank => blank,
        NoAgentsConfigured none => none,
        AgentSelectionRequired required => required
    };
}
