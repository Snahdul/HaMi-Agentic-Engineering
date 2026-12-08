# HaMi.Agentic.Templates
Native .NET project template for an application using the accepted HaMi Agentic Foundation.
Install the local candidate package with dotnet new install, then create a project with dotnet new hami-agentic -n MyApplication.
Use an explicitly trusted NuGet source containing the two matching Foundation packages and their existing MAF dependencies. Restore with --locked-mode.
The initial executable is a deterministic offline smoke test, not a provider or domain implementation. No dynamic module loader or credentials are installed.
Version 0.1.0-rc.1 is an unpublished candidate.
