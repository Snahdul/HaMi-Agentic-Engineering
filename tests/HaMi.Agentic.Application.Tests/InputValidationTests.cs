using HaMi.Agentic.Application;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Application.Tests;

[TestClass]
[TestCategory("Contract")]
[TestCategory("Unit")]
public sealed class InputValidationTests
{
    [TestMethod]
    [Description("Valid input is trimmed at its boundaries while preserving internal characters and the original received text.")]
    [DataRow("Hallo HaMi", "Hallo HaMi")]
    [DataRow("  Hallo HaMi  ", "Hallo HaMi")]
    [DataRow("\t\r\nHallo  HaMi\r\nZweite Zeile\t", "Hallo  HaMi\r\nZweite Zeile")]
    [DataRow("\u00A0\u2003Äöü 😀\u2003", "Äöü 😀")]
    public void Create_ValidInput_TrimsEdgesAndPreservesOriginal(string source, string expected)
    {
        var received = new TextReceived(source);

        var actual = Match(ValidatedInput.Create(received));

        Assert.IsInstanceOfType<ValidatedInput>(actual);
        Assert.AreEqual(expected, ((ValidatedInput)actual).Text);
        Assert.AreEqual(source, received.Text);
    }

    [TestMethod]
    [Description("Empty or whitespace-only text produces BlankInput.")]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("\t\r\n")]
    [DataRow("\u00A0\u2003")]
    public void Create_BlankInput_ReturnsBlankInput(string source)
    {
        Assert.AreEqual(new BlankInput(), Match(ValidatedInput.Create(new TextReceived(source))));
    }

    [TestMethod]
    [Description("A missing received input produces MissingInput.")]
    public void Create_NullInput_ReturnsMissingInput()
    {
        Assert.AreEqual(new MissingInput(), Match(ValidatedInput.Create(null)));
    }

    [TestMethod]
    [Description("A received input with missing text produces MissingInput.")]
    public void Create_NullText_ReturnsMissingInput()
    {
        Assert.AreEqual(new MissingInput(), Match(ValidatedInput.Create(new TextReceived(null!))));
    }

    [TestMethod]
    [Description("ValidatedInput is sealed and exposes neither a public constructor nor a writable Text property.")]
    public void ValidatedInput_HasNoPublicConstructorOrTextSetter()
    {
        Assert.IsTrue(typeof(ValidatedInput).IsSealed);
        Assert.AreEqual(0, typeof(ValidatedInput).GetConstructors().Length);
        Assert.IsFalse(typeof(ValidatedInput).GetProperty(nameof(ValidatedInput.Text))!.CanWrite);
    }

    private static object Match(InputValidationResult result) => result switch
    {
        ValidatedInput validated => validated,
        MissingInput missing => missing,
        BlankInput blank => blank
    };
}
