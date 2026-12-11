# HaMi.Agentic.Templates
Native .NET project template for an application using the accepted HaMi Agentic Foundation.
Install the local candidate package with dotnet new install, then create a project with dotnet new hami-agentic -n MyApplication.
Use an explicitly trusted NuGet source containing the two matching Foundation packages and M2 dependencies. Restore with --locked-mode.
The generated application uses the native Generic Host and M2 dynamic composition. Configure an existing definitions directory, explicitly admitted module paths, and an authorized client. The optional external scripted client is for offline acceptance only; no provider credentials or fixed domain agents are installed.
Version 0.1.0-rc.5 is an unpublished candidate. Requires .NET 11 and Microsoft.AspNetCore.App 11.0 (shared framework, no web server).

The generated application has its own Directory.Packages.props with exact Foundation versions and a matching lockfile.
