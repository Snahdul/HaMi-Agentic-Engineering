using HaMi.Agentic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Tests;

[TestClass]
public sealed class InputValidationAcceptanceTests
{
    // Unicode White_Space property, independently enumerated (25 BMP code points).
    private const string WhiteSpace = "\u0009\u000A\u000B\u000C\u000D\u0020\u0085\u00A0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A\u2028\u2029\u202F\u205F\u3000";

    [TestMethod]
    [Description("IV-AC07/09/12: Success is a valid typed value; exact ordinal slice, no alteration of inner characters, no change to the original, no content policy.")]
    [DataRow("Wie ist das Wetter in Trier?", "Wie ist das Wetter in Trier?")]
    [DataRow(" \tWie ist das Wetter in Trier?\r\n", "Wie ist das Wetter in Trier?")]
    [DataRow(" x ", "x")]
    [DataRow(" \0 ", "\0")]
    [DataRow(" \u200B ", "\u200B")]
    [DataRow("\uFEFFx\uFEFF", "\uFEFFx\uFEFF")]
    [DataRow(" \u180E\u001C\u001D\u001E\u001F ", "\u180E\u001C\u001D\u001E\u001F")]
    [DataRow(" \u00A0Mu\u0308nchen  \t\r\n\u2003\0\U0001F326 \u3000", "Mu\u0308nchen  \t\r\n\u2003\0\U0001F326")]
    public void Create_ValidInput_ProducesExactGuaranteedValue(string original, string expected)
        => AssertSuccess(original, expected);

    [TestMethod]
    [Description("IV-AC07/09: Every Unicode White_Space member is removed at both boundaries but preserved internally.")]
    public void Create_EachWhiteSpaceMember_OnlyRemovesEdges()
    {
        foreach (var c in WhiteSpace)
            AssertSuccess(c + "x" + c + "y" + c, "x" + c + "y");

        AssertSuccess(WhiteSpace + "x" + WhiteSpace, "x");
    }

    [TestMethod]
    [Description("IV-AC07/09/12: A long materialized input has no added length or language policy.")]
    public void Create_LongInput_PreservesValue()
    {
        var expected = new string('x', 65536) + "\0!";
        AssertSuccess(" " + expected + "\t", expected);
    }

    [TestMethod]
    [Description("IV-AC07/10/11: Empty or wholly White_Space input yields only the explicit blank alternative.")]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("\t\r\n")]
    [DataRow("\u00A0\u2003")]
    public void Create_BlankInput_ReturnsBlank(string original) => AssertBlank(original);

    [TestMethod]
    [Description("IV-AC07/10: All 25 White_Space members alone and together are blank; success must never carry an invalid value.")]
    public void Create_EveryWhiteSpaceMember_IsBlank()
    {
        foreach (var c in WhiteSpace)
            AssertBlank(c.ToString());

        AssertBlank(WhiteSpace);
    }

    [TestMethod]
    [Description("IV-AC08: Aliasing, copying a reference, boxing/unboxing through object and re-reading after another creation preserve the value and its invariant.")]
    public void Create_RegularReferenceCopies_PreserveGuarantees()
    {
        var received = Receive("  x  ");
        var first = Success(ValidatedInput.Create(received));
        var alias = first;
        object boxedReference = first;
        var copy = (ValidatedInput)boxedReference;
        AssertInvariant(first);
        AssertInvariant(alias);
        AssertInvariant(copy);
        var second = Success(ValidatedInput.Create(Receive(" y ")));
        Assert.AreEqual("y", second.Text);
        AssertInvariant(second);
        Assert.AreEqual("x", first.Text);
        Assert.AreEqual("x", alias.Text);
        Assert.AreEqual("x", copy.Text);
        Assert.AreEqual("  x  ", received.Text);
    }

    private static InputReceived Receive(string original) => InputReception.Receive(original) switch
    {
        InputReceived value => value,
        InputMissing => throw new AssertFailedException("Expected successful reception.")
    };

    private static ValidatedInput Success(InputValidationResult result) => result switch
    {
        ValidatedInput value => value,
        BlankInput => throw new AssertFailedException("Expected a valid value, not BlankInput.")
    };

    private static void AssertSuccess(string original, string expected)
    {
        var received = Receive(original);
        var value = Success(ValidatedInput.Create(received));
        AssertInvariant(value);
        Assert.IsTrue(string.Equals(expected, value.Text, StringComparison.Ordinal));
        Assert.IsTrue(string.Equals(original, received.Text, StringComparison.Ordinal));
    }

    private static void AssertInvariant(ValidatedInput value)
    {
        Assert.IsNotNull(value);
        Assert.IsNotNull(value.Text);
        Assert.IsTrue(value.Text.Length > 0);
        Assert.IsFalse(WhiteSpace.Contains(value.Text[0]));
        Assert.IsFalse(WhiteSpace.Contains(value.Text[^1]));
    }

    private static void AssertBlank(string original)
    {
        var received = Receive(original);
        Assert.IsTrue(ValidatedInput.Create(received) switch
        {
            ValidatedInput => false,
            BlankInput => true
        });
        Assert.IsTrue(string.Equals(original, received.Text, StringComparison.Ordinal));
    }
}
