using Microsoft.Extensions.AI;
using Prompty.Core;

namespace HaMi.Agentic.Application;

internal union IntentPromptResult(IntentPromptPrepared, InvalidIntentPrompt, IntentRecognitionCancelled);

internal sealed record IntentPromptPrepared(ChatMessage Message);

internal static class IntentPrompt
{
    static IntentPrompt() => _ = new PromptyBuilder();

    /// <summary>
    /// Prepares a trusted prompt asset using the native Prompty pipeline, without a provider.
    /// </summary>
    /// <remarks>
    /// Only prompt metadata and the candidates input are supported. The generic file loader
    /// is deliberately not used, so environment and file references are not resolved.
    /// The caller supplies a trusted path. No execution configuration is taken from the asset.
    /// </remarks>
    internal static async Task<IntentPromptResult> PrepareAsync(
        string path, string candidatesJson, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return new IntentRecognitionCancelled();
        }

        try
        {
            var text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            var data = FrontmatterParser.Parse(text);
            if (data.Keys.Any(key => key is not ("name" or "description" or "inputs" or "template" or "instructions")))
            {
                return new InvalidIntentPrompt();
            }

            var agent = Agent.Load(data);
            if (agent.Inputs is not { Count: 1 } ||
                agent.Inputs[0] is not { Name: "candidates", Kind: "string", Required: true } ||
                agent.Template?.Format?.Kind != "jinja2" ||
                agent.Template?.Parser?.Kind != "prompty" ||
                string.IsNullOrWhiteSpace(agent.Instructions))
            {
                return new InvalidIntentPrompt();
            }

            var messages = await Pipeline.PrepareAsync(agent, new() { ["candidates"] = candidatesJson })
                .ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested)
            {
                return new IntentRecognitionCancelled();
            }

            if (messages.Count != 1 || messages[0].Role != Role.System ||
                messages[0].Parts.Any(part => part is not TextPart) ||
                string.IsNullOrWhiteSpace(messages[0].Text) ||
                !messages[0].Text.Contains(candidatesJson, StringComparison.Ordinal))
            {
                return new InvalidIntentPrompt();
            }

            return new IntentPromptPrepared(new ChatMessage(ChatRole.System, messages[0].Text));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new IntentRecognitionCancelled();
        }
        catch (Exception)
        {
            // File and Prompty boundary: loading or rendering failures cannot trigger a request.
            return new InvalidIntentPrompt();
        }
    }
}
