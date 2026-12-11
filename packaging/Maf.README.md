# HaMi.Agentic.Maf
Microsoft Agent Framework integration for HaMi.Agentic.
Provides the accepted M1 intent recognition, capability matching and bounded native execution adapters, and M2 dynamic composition of trusted Prompt YAML and explicitly admitted modules. Includes authorized text context provision with run-bound native projection (#78). Embedded versioned prompts are part of the assembly.
The trusted application supplies authorized clients and concrete tool permissions; the package does not configure providers or credentials.
Target: .NET 11.0. Microsoft.Agents.AI 1.29.0, Microsoft.Agents.AI.Declarative 1.29.0-rc1 and Microsoft.Extensions.AI 11.1.0. MIT software license.
Source revision: https://github.com/Snahdul/HaMi-Agentic-Engineering/commit/3cd9415c6a8be868e61b8b70f7eb364575955130
0.1.0-rc.5 is an unpublished candidate. See the repository Manifest and ADR-0001.

RC.5 aligns the .NET 11 dependency graph using native Central Package Management; provider-specific dependencies remain outside the Foundation. See issue #86.
