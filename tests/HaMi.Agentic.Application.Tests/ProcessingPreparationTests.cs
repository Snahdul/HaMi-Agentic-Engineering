using HaMi.Agentic.Application;
using Microsoft.Agents.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Application.Tests;

[TestClass]
[TestCategory("Contract")]
public sealed class ProcessingPreparationTests
{
    [TestMethod]
    [Description("Receiving and validating text without configured agents produces NoAgentsConfigured rather than a processing success.")]
    [TestCategory("Integration")]
    [TestCategory("Acceptance")]
    public async Task Prepare_ReceivedAndValidatedTextWithoutAgents_ReturnsNoAgentsConfigured()
    {
        using var reader = new StringReader("  Hallo HaMi  ");
        var received = await new InputReceiver().ReceiveAsync(reader, 100, CancellationToken.None);
        var input = received switch
        {
            TextReceived text => Validate(text),
            InvalidInput or ReadFailed or InputLimitExceeded or InputCancelled =>
                throw new AssertFailedException("Expected successful input reception.")
        };

        Assert.AreEqual("Hallo HaMi", input.Text);
        Assert.AreEqual(new NoAgentsConfigured(), Match(ProcessingPreparation.Prepare(input, new ServiceCollection())));
    }

    [TestMethod]
    [Description("Unrelated service registrations produce NoAgentsConfigured without modifying the service collection.")]
    [TestCategory("Unit")]
    public void Prepare_UnrelatedServices_ReturnsNoAgentsConfigured()
    {
        var services = new ServiceCollection();
        services.AddSingleton("unrelated");

        Assert.AreEqual(new NoAgentsConfigured(), Match(ProcessingPreparation.Prepare(Validate(new TextReceived("Hallo")), services)));
        Assert.HasCount(1, services);
    }

    [TestMethod]
    [Description("A keyed or unkeyed agent registration requires selection with the same validated input, without invoking the factory or modifying the service collection.")]
    [TestCategory("Unit")]
    [DataRow(false)]
    [DataRow(true)]
    public void Prepare_AgentRegistration_RequiresSelectionWithoutResolvingAgent(bool keyed)
    {
        var input = Validate(new TextReceived("Hallo"));
        var services = new ServiceCollection();
        if (keyed)
        {
            services.AddKeyedSingleton<AIAgent>("agent", (_, _) =>
                throw new AssertFailedException("Agent factory must not run."));
        }
        else
        {
            services.AddSingleton<AIAgent>(_ =>
                throw new AssertFailedException("Agent factory must not run."));
        }

        var actual = Match(ProcessingPreparation.Prepare(input, services));

        Assert.IsInstanceOfType<AgentSelectionRequired>(actual);
        Assert.AreSame(input, ((AgentSelectionRequired)actual).Input);
        Assert.HasCount(1, services);
    }

    private static ValidatedInput Validate(TextReceived input) => ValidatedInput.Create(input) switch
    {
        ValidatedInput validated => validated,
        MissingInput or BlankInput => throw new AssertFailedException("Expected valid test input.")
    };

    private static object Match(ProcessingPreparationResult result) => result switch
    {
        NoAgentsConfigured none => none,
        AgentSelectionRequired required => required
    };
}
