using HaMi.Agentic.Application;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Application.Tests;

[TestClass]
public sealed class InputReceiverTests
{
    [TestMethod]
    public void Receive_PreservesInputText()
    {
        const string expected = "Hallo HaMi";
        using var input = new StringReader(expected);
        var receiver = new InputReceiver();

        var actual = receiver.Receive(input);

        Assert.AreEqual(expected, actual);
    }
}
