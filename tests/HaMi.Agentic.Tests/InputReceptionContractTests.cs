using HaMi.Agentic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Reflection;

namespace HaMi.Agentic.Tests;

[TestClass]
public sealed class InputReceptionContractTests
{
    [TestMethod]
    [Description("IR-I02, AC08: Both declared result alternatives can be explicitly distinguished by an exhaustive switch in a separate consumer assembly.")]
    public void Result_BothAlternatives_AreExplicitlyDistinguishable()
    {
        InputReceptionResult received = new InputReceived("original");
        InputReceptionResult missing = new InputMissing();

        Assert.AreEqual("original", Interpret(received));
        Assert.IsNull(Interpret(missing));
    }

    private static string? Interpret(InputReceptionResult result) => result switch
    {
        InputReceived received => received.Text,
        InputMissing => null
    };

    [TestMethod]
    [Description("T01, IR-I02, AC08: The success payload is a publicly readable non-nullable string without setter, and missing carries no public instance data.")]
    public void Result_Payload_RespectsContract()
    {
        var property = typeof(InputReceived).GetProperty(nameof(InputReceived.Text));
        Assert.IsNotNull(property);
        Assert.AreEqual(typeof(string), property.PropertyType);
        Assert.IsTrue(property.GetMethod?.IsPublic == true);
        Assert.IsFalse(property.CanWrite);
        Assert.AreEqual(NullabilityState.NotNull, new NullabilityInfoContext().Create(property).ReadState);
        Assert.AreEqual(0, typeof(InputMissing).GetProperties(BindingFlags.Public | BindingFlags.Instance).Length);
        Assert.AreEqual(0, typeof(InputMissing).GetFields(BindingFlags.Public | BindingFlags.Instance).Length);
        Assert.AreEqual("original", new InputReceived("original").Text);
    }
}
