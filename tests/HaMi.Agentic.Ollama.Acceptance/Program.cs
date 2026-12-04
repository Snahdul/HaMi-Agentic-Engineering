using HaMi.Agentic.Ollama.Acceptance;
using Microsoft.Extensions.AI;
using OllamaSharp;

if (args.Length is < 1 or > 2 ||
    args[0] is not ("llama3.2:latest" or "granite4.1:8b" or "granite4.2:8b" or "phi4:latest") ||
    (args.Length == 2 && (!int.TryParse(args[1], out _) || int.Parse(args[1]) is < 1 or > 3600)))
{
    Console.Error.WriteLine("Usage: <installed-model> [timeout-seconds: 1..3600]");
    return 2;
}

var timeout = TimeSpan.FromSeconds(args.Length == 2 ? int.Parse(args[1]) : 300);
using var shutdown = new CancellationTokenSource();
ConsoleCancelEventHandler cancel = (_, e) =>
{
    e.Cancel = true;
    shutdown.Cancel();
};
Console.CancelKeyPress += cancel;
try
{
    using var http = new HttpClient(new HttpClientHandler
    {
        UseProxy = false,
        AllowAutoRedirect = false
    })
    {
        BaseAddress = new Uri("http://127.0.0.1:11434"),
        Timeout = Timeout.InfiniteTimeSpan
    };
    using IChatClient client = new ChatClientBuilder(new OllamaApiClient(http, args[0]))
        .ConfigureOptions(options =>
        {
            options.Temperature = 0;
            options.MaxOutputTokens = 256;
        })
        .Build();
    Console.WriteLine($"Model={args[0]}; timeout={timeout.TotalSeconds}s per case; temperature=0; maxOutputTokens=256");
    return await AcceptanceRunner.RunAsync(client, timeout, shutdown.Token);
}
finally
{
    Console.CancelKeyPress -= cancel;
}
