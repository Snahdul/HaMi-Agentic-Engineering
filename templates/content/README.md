# AgenticStarter

M3 release candidate 0.1.0-rc.1. The default executable is a deterministic offline smoke test, not a production host.
The shared Foundation packages are built from M1 (5d98114dcfd779320ec1be7b77eee6a15ce641a9).
This example is an offline dummy smoke test. Scripted model responses are not semantic evaluation.
Use the explicitly supplied local NuGet feed; no credentials or provider settings are embedded.

Extend the application-specific output and agents, supply an authorized IChatClient,
and keep the existing generic processing/authorization/execution contracts unchanged.
No dynamic loader is installed by default.

Engineering basis:
- Manifest: https://github.com/Snahdul/HaMi-Agentic-Engineering/blob/5d98114dcfd779320ec1be7b77eee6a15ce641a9/MANIFEST.md
- ADR-0001: https://github.com/Snahdul/HaMi-Agentic-Engineering/blob/5d98114dcfd779320ec1be7b77eee6a15ce641a9/docs/decisions/ADR-0001-agent-execution-and-result-boundary.md
- M1: https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/64
- M2: https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/66

Issue-driven, ATDD/TDD, DbC, independent verification and owner acceptance.
The included GitHub issue/PR templates, build settings and licenses originate in M1.
