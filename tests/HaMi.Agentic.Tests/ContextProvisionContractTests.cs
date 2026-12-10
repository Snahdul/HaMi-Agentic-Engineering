using HaMi.Agentic;
using HaMi.Agentic.Maf;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Tests;

[TestClass]
public sealed class ContextProvisionContractTests
{
    [TestMethod]
    public void SnapshotConstructionAndClosedAlternatives()
    {
        Assert.IsTrue(ContextProvided.Create(null) is ContextProvisionFailed);
        foreach (var text in new[] { "", "  ", "  context\n\t " })
        {
            var result = ContextProvided.Create(text);
            Assert.IsTrue(result.Value is ContextProvided);
            Assert.AreEqual(text, ((ContextProvided)result.Value!).Text);
        }
        Assert.IsTrue(typeof(ContextProvided).IsSealed);
        Assert.AreEqual(0, typeof(ContextProvided).GetConstructors().Length);
        Assert.IsFalse(typeof(ContextProvided).GetProperty(nameof(ContextProvided.Text))!.CanWrite);
        Assert.IsTrue(typeof(ContextProvisionFailed).IsSealed);
        Assert.IsTrue(typeof(ContextProvisionCancelled).IsSealed);
        Assert.AreEqual(0, typeof(ContextProvisionFailed).GetProperties().Length);
        Assert.AreEqual(0, typeof(ContextProvisionCancelled).GetProperties().Length);
        Assert.AreEqual(0, Classify(default(ContextProvisionResult)));
        Assert.AreEqual(1, Classify(ContextProvided.Create("x")));
        Assert.AreEqual(2, Classify(new ContextProvisionFailed()));
        Assert.AreEqual(3, Classify(new ContextProvisionCancelled()));
    }

    private static int Classify(ContextProvisionResult result)
    {
        if (result.Value is null) return 0;
        return result switch
        {
            ContextProvided => 1,
            ContextProvisionFailed => 2,
            ContextProvisionCancelled => 3
        };
    }

    [TestMethod]
    public void ContextTypesStayOutsideCore()
    {
        Assert.AreNotSame(typeof(IAgentExecution<string>).Assembly, typeof(ContextProvided).Assembly);
        Assert.IsFalse(typeof(IAgentExecution<string>).Assembly.GetReferencedAssemblies().Any(a =>
            a.Name!.StartsWith("Microsoft.Agents") || a.Name.StartsWith("Microsoft.Extensions.AI")));
        CollectionAssert.AreEqual(new[] { typeof(ExecutionGranted<string>), typeof(CancellationToken) },
            typeof(IAgentExecution<string>).GetMethod("ExecuteAsync")!.GetParameters().Select(p => p.ParameterType).ToArray());
    }
}
