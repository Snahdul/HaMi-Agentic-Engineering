using HaMi.Agentic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Tests;

[TestClass]
public sealed class InputReceptionAcceptanceTests
{
    [TestMethod]
    [Description("IR-P01, Q01, AC01.1-4: Reception preserves each complete reference input, without interpreting the question or requiring a location.")]
    [DataRow("Wie ist das Wetter in Trier?")]
    [DataRow("Was ist Klima?")]
    [DataRow("Was ist Wetter?")]
    [DataRow("Wie ist das Wetter?")]
    public void Receive_ReferenceText_PreservesOrdinalText(string input)
        => AssertReceived(input);

    [TestMethod]
    [Description("IR-Q01, I01, AC02.1: Ordinal text equality preserves leading and trailing whitespace, internal spaces, Unicode and line endings, without normalization.")]
    [DataRow(" \tWie ist das Wetter in München?  \r\n\t")]
    [DataRow("Wie ist das Wetter  in Mu\u0308nchen?\n\r\n\r")]
    [DataRow("Wie ist das Wetter in München? \U0001F326")]
    public void Receive_ExactCharacters_PreservesOrdinalText(string input)
        => AssertReceived(input);

    [TestMethod]
    [Description("IR-Q01, I01, AC02.2: Empty and whitespace-only strings are successful reception, not validation failures.")]
    [DataRow("")]
    [DataRow(" \t\r\n")]
    [DataRow("\u00A0\u2003")]
    public void Receive_EmptyOrWhitespace_IsReceived(string input)
        => AssertReceived(input);

    [TestMethod]
    [Description("IR-P01, Q01, I01: A larger already materialized string with an embedded NUL is received unchanged; this sample is not a new size or character policy.")]
    public void Receive_MaterializedText_DoesNotApplyValidation()
        => AssertReceived(new string('x', 65536) + "\0" + "Ende");

    [TestMethod]
    [Description("IR-P01, Q02, I02, AC03: A missing string returns InputMissing, not a null/default status, an empty success or an exception.")]
    public void Receive_Null_IsMissing()
    {
        var result = InputReception.Receive(null);
        Assert.IsTrue(result switch
        {
            InputReceived => false,
            InputMissing => true
        });
    }

    private static void AssertReceived(string input)
    {
        var result = InputReception.Receive(input);
        var text = result switch
        {
            InputReceived received => received.Text,
            InputMissing => null
        };
        Assert.IsNotNull(text);
        Assert.IsTrue(string.Equals(input, text, StringComparison.Ordinal),
            "Reception must preserve the complete ordinal character sequence.");
    }
}
