using System.Diagnostics;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Application.Tests;

[TestClass]
[TestCategory("Acceptance")]
[TestCategory("Ollama")]
public sealed class OllamaProcessingTests
{
    [TestMethod]
    [DataRow("Warum ist der Himmel blau?", "knowledge", "Rayleigh")]
    [DataRow("Kannst du das für mich erledigen?", "assistance", "?")]
    public async Task Process_RealModel_SelectsAndExecutesNativeAgent(
        string question, string expectedAgent, string expectedAnswerFragment)
    {
        var model = Environment.GetEnvironmentVariable("HAMI_OLLAMA_MODEL");
        if (string.IsNullOrWhiteSpace(model))
        {
            Assert.Inconclusive("Set HAMI_OLLAMA_MODEL to an installed local model to run Ollama acceptance.");
            return;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = AppContext.BaseDirectory
        };
        startInfo.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "HaMi.Agentic.Console.dll"));
        startInfo.ArgumentList.Add(model);

        using var process = Process.Start(startInfo)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteLineAsync(question);
        process.StandardInput.Close();
        await process.WaitForExitAsync();
        var answer = await stdout;
        var diagnostics = await stderr;

        Console.WriteLine(diagnostics);
        Console.WriteLine(answer);
        Assert.AreEqual(0, process.ExitCode, diagnostics);

        const string prefix = "ROUTING_PROPOSAL ";
        var proposalStart = diagnostics.IndexOf(prefix, StringComparison.Ordinal);
        Assert.IsTrue(proposalStart >= 0, diagnostics);
        proposalStart += prefix.Length;
        var proposalEnd = diagnostics.IndexOf("MODEL_RESPONSE stage=routing", proposalStart, StringComparison.Ordinal);
        Assert.IsTrue(proposalEnd > proposalStart, diagnostics);
        using var proposal = JsonDocument.Parse(diagnostics[proposalStart..proposalEnd].Trim());
        Assert.AreEqual(expectedAgent, proposal.RootElement.GetProperty("route").GetString());

        var responses = diagnostics.Split('\n')
            .Where(line => line.StartsWith("MODEL_RESPONSE ", StringComparison.Ordinal))
            .ToArray();
        Assert.HasCount(2, responses);
        StringAssert.Contains(responses[0], "stage=routing");
        StringAssert.Contains(responses[1], "stage=execution");
        foreach (var response in responses)
        {
            StringAssert.Contains(response, "finishReason=stop");
            StringAssert.Contains(response, "messages=1 shape=assistant:TextContent");
        }
        Assert.IsFalse(string.IsNullOrWhiteSpace(answer));
        StringAssert.Contains(answer, expectedAnswerFragment);
    }
}
