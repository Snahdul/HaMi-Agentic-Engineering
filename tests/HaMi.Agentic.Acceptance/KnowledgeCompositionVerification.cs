using HaMi.Agentic.Agents;
using HaMi.Agentic.Application;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using System.Runtime.CompilerServices;

namespace HaMi.Agentic.Acceptance;

public static class KnowledgeCompositionVerification
{
    public static async Task<int> RunAsync()
    {
        using var client = new ProbeClient();
        var path = Path.Combine(AppContext.BaseDirectory, "Agents");
        var weather = await AgentDefinition.LoadAsync(Path.Combine(path,"Weather.yaml"),default);
        var assistance = await AgentDefinition.LoadAsync(Path.Combine(path,"Assistance.yaml"),default);
        var definition = await AgentDefinition.LoadAsync(Path.Combine(path,"Knowledge.yaml"),default);
        var knowledge = KnowledgeAgent.Create(client, definition);
        Check(knowledge.Id == "knowledge" && knowledge.Name == "knowledge" && knowledge.Description == definition.Description && client.Calls == 0, "identity and zero calls on creation");
        Check(weather.Name == "weather" && assistance.Name == "assistance" && assistance.Description.TrimEnd() == "Helps users clarify their goals, understand available capabilities and identify suitable ways to achieve their intended outcomes.", "canonical metadata");
        try { KnowledgeAgent.Create(client, weather); throw new Exception("Weather executable"); } catch (InvalidDataException) {}
        try { KnowledgeAgent.Create(client, assistance); throw new Exception("Assistance executable"); } catch (InvalidDataException) {}
        Check(client.Calls == 0,"unsupported definitions not executable");
        var application = new AgenticApplication(new AgentRouting(new IntentRecognition(client)));
        var execution = new AgentExecution();
        const string input = "Was ist eine Primzahl?";
        client.Answer = "{\"route\":\"knowledge\"}";
        var selected = await application.ExecuteAsync(new StringReader(input),1000,[knowledge],default);
        Check(selected is AgentSelected s && ReferenceEquals(s.Agent,knowledge) && s.Input.Text==input && client.Calls == 1,"routing selects native instance");
        var selection=selected is AgentSelected chosen ? chosen : throw new Exception("No selection");
        client.Answer="Antwort";
        var result=await execution.ExecuteAsync(selection,[knowledge],default);
        Check(result is AgentExecutionCompleted {Text:"Antwort"} && client.Calls == 2,"native execution exactly once");
        Check(client.Messages.Count==1 && client.Messages[0].Role==ChatRole.User && client.Messages[0].Text==input && client.Options is not null && client.Options.Instructions==definition.Instructions && client.Options.ToolMode==ChatToolMode.None && (client.Options.Tools is null or {Count:0}) && client.Options.MaxOutputTokens==512,"native options");
        client.ReturnTool=true;
        result=await execution.ExecuteAsync(selection,[knowledge],default);
        Check(result is InvalidAgentExecutionResponse && client.Calls==3,"unexpected tool returned once and rejected");
        client.ReturnTool=false;
        client.Answer="Antwort 2";
        result=await execution.ExecuteAsync(selection,[knowledge],default);
        Check(result is AgentExecutionCompleted {Text:"Antwort 2"} && client.Messages.Count==1 && client.Calls==4,"fresh session");
        result=await execution.ExecuteAsync(selection,[],default);
        Check(result is AgentExecutionNotAuthorized && client.Calls==4,"no authorization no request");
        Console.WriteLine("STABLE_NATIVE_COMPOSITION_PASS");
        return 0;
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
        Console.WriteLine("PASS " + label);
    }

    private sealed class ProbeClient : IChatClient
    {
        public int Calls {get;private set;}
        public string Answer {get;set;}="Probe";
        public bool ReturnTool {get;set;}
        public List<ChatMessage> Messages {get;private set;}=[];
        public ChatOptions? Options {get;private set;}
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,ChatOptions? options=null,CancellationToken cancellationToken=default)
        {
            Calls++; Messages=messages.ToList(); Options=options;
            if(Calls>4) throw new Exception("Unexpected call");
            return Task.FromResult(ReturnTool
                ? new ChatResponse(new ChatMessage(ChatRole.Assistant,[new FunctionCallContent("call-1","unknown")])) {FinishReason=ChatFinishReason.ToolCalls}
                : new ChatResponse(new ChatMessage(ChatRole.Assistant,Answer)) {FinishReason=ChatFinishReason.Stop});
        }
        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,ChatOptions? options=null,[EnumeratorCancellation] CancellationToken cancellationToken=default)
        {
            await Task.CompletedTask;
            throw new NotSupportedException();
    #pragma warning disable CS0162
            yield break;
        }
        public object? GetService(Type serviceType,object? serviceKey=null)=>serviceKey is null && serviceType.IsInstanceOfType(this)?this:null;
        public void Dispose(){}
    }
}
