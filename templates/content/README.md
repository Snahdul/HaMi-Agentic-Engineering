# AgenticStarter

Application template 0.1.0-rc.6, using the unchanged Foundation libraries 0.1.0-rc.5. The Foundation packages contain the accepted Foundation source including issues #76 and #78
(3cd9415c6a8be868e61b8b70f7eb364575955130). The template owns the application composition root
and uses the native .NET Generic Host, M2 `MafAgentComposition`, and `AgentProcessing<string>`.
No fixed domain agent, source copy, provider or secret is installed. Requires .NET 11.0
and Microsoft.AspNetCore.App 11.0 shared framework (no HTTP server).

The independent Directory.Packages.props fixes the two Foundation package versions.
Use the explicitly supplied trusted local NuGet sources, `dotnet restore --locked-mode`,
and `dotnet build -c Release --no-restore`.

## Start with an empty offer, offline

Create an empty `definitions` directory and a UTF-8 `responses.json` containing `[]`.

    dotnet run --no-build -c Release -- --DefinitionsDirectory definitions --OfflineResponses responses.json --ListOnly true

The host reports an empty offer and zero fixture calls. Add a tool-free native Prompt
YAML file (`kind`, `name`, `description`, `instructions`) to the configured directory.
Repeat the command without rebuilding. Supply absolute trusted module paths as
`--TrustedModulePaths:0 <absolute-dll-path>`, `--TrustedModulePaths:1 ...`; only admit
reviewed modules and dependencies. A module exports exactly one compatible public
concrete `IAgentExecution<string>`; its dependencies resolve from host DI. ALC is not
a sandbox. Remove an entry and restart to remove its capability. No hot reload.

For processing, omit `--ListOnly`, supply `--Input "..."`, and allow specific
capabilities with `--AllowedCapabilities:0 <id>` (default deny). The allowlist is trusted
host configuration, not part of user input. It never grants tool rights beyond the
executor's existing scope. A result reports the contract outcome; exit 0 means a
normal outcome, not necessarily execution success. Technical failure is nonzero,
cancellation 130. Configure preferences/permissions for your actual application.

`OfflineResponses` is an explicit test-only binding. Each ordered JSON entry supplies
`Structured` (true for recognition/routing), `Response` (serialized structured JSON
or final plain text), optional `ExpectedUser` and `ExpectedInstructions`.
These are scripted fixtures, not a model-quality test. For real operation call the public `AgenticApplicationHost.RunAsync(args, client, cancellationToken)`
with your authorized `IChatClient` (do not simultaneously configure OfflineResponses) and supply
provider-specific limits/credentials through trusted configuration. Keep provider
secrets out of source, YAML and logs. The string output is the starter application's
choice; adapt the shared output type and compatible modules for your domain.

Engineering basis:
- Manifest: https://github.com/Snahdul/HaMi-Agentic-Engineering/blob/3cd9415c6a8be868e61b8b70f7eb364575955130/MANIFEST.md
- ADR-0001: https://github.com/Snahdul/HaMi-Agentic-Engineering/blob/3cd9415c6a8be868e61b8b70f7eb364575955130/docs/decisions/ADR-0001-agent-execution-and-result-boundary.md
- M1: https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/64
- M2: https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/70
- M3: https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/73

Issue-driven, ATDD/TDD, DbC, independent verification and owner acceptance.


## Request cancellation

The public single-request host method accepts a caller-owned CancellationToken.
The native Generic Host stopping token is linked to it for startup, composition
and processing. The caller retains its client and cancellation source.
The host owns the linked source and disposes its successfully composed executors.
An observed cancellation before terminal acceptance returns exit code 130,
without subsequent dispatch or a domain output. A completed accepted result
is not reinterpreted when the caller later cancels or the host shuts down.
Already initiated effects are not guaranteed to be reversed. Unrelated failures,
including cleanup faults, are technical failures rather than automatic cancellation.
Normal host shutdown uses its own native budget, not the cancelled request token.
See issue #85.
