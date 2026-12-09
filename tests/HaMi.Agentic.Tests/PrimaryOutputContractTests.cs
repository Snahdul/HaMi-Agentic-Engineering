using System.Runtime.CompilerServices;
using HaMi.Agentic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Tests;

internal union PrimaryOutputFixture(FoundOutput, NoAnswerOutput);
internal sealed record FoundOutput(string Value);
internal sealed class NoAnswerOutput;
internal union NullableOutputFixture(string?, int);

[TestClass]
public sealed class PrimaryOutputContractTests
{
    private readonly record struct OrdinaryOutput(int Number);
    private sealed class BrokenUnion : IUnion
    {
        public object? Value => throw new InvalidOperationException("Test fixture getter failure");
    }

    [TestMethod]
    [Description("AC01: an empty native union is not a present primary output, including a boxed union.")]
    public void EmptyUnionIsExecutionFailure()
    {
        Assert.IsTrue(ExecutionCompleted<PrimaryOutputFixture>.Create(default) is ExecutionFailed);
        Assert.IsTrue(ExecutionCompleted<object>.Create((object)default(PrimaryOutputFixture)) is ExecutionFailed);
    }

    [TestMethod]
    [Description("AC01: a null-valued nullable union case cannot complete this non-null output contract.")]
    public void NullUnionCaseIsExecutionFailure()
    {
        var empty = new NullableOutputFixture((string?)null);
        Assert.IsTrue(ExecutionCompleted<NullableOutputFixture>.Create(empty) is ExecutionFailed);
    }

    [TestMethod]
    [Description("AC02: present native union alternatives are returned unchanged, including a valid domain non-fulfillment.")]
    public void PresentUnionCasesArePreserved()
    {
        PrimaryOutputFixture found = new FoundOutput("answer");
        PrimaryOutputFixture noAnswer = new NoAnswerOutput();
        AssertCompleted(found);
        AssertCompleted(noAnswer);
        AssertCompleted<object>(found);
        AssertCompleted<NullableOutputFixture>(new NullableOutputFixture(0));
    }

    [TestMethod]
    [Description("AC03: reject null, not legitimate ordinary default values or DTOs.")]
    public void OtherPrimaryOutputsAreUnchanged()
    {
        Assert.IsTrue(ExecutionCompleted<string>.Create(null) is ExecutionFailed);
        AssertCompleted(0);
        AssertCompleted(false);
        AssertCompleted(default(OrdinaryOutput));
        AssertCompleted("answer");
        AssertCompleted(new FoundOutput("answer"));
    }

    [TestMethod]
    [Description("AC05: a failing IUnion getter yields technical failure, not completion or an escaping exception.")]
    public void BrokenUnionGetterIsExecutionFailure()
    {
        Assert.IsTrue(ExecutionCompleted<BrokenUnion>.Create(new BrokenUnion()) is ExecutionFailed);
    }

    private static void AssertCompleted<T>(T expected) where T : notnull
    {
        var result = ExecutionCompleted<T>.Create(expected);
        Assert.IsTrue(result.Value is ExecutionCompleted<T>);
        var completed = (ExecutionCompleted<T>)result.Value!;
        Assert.AreEqual(expected, completed.Output);
    }
}
