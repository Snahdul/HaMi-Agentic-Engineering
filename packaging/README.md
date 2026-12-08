# Foundation packaging and application template

The accepted M2 Foundation source and the regular solution build remain unchanged. The packaging
metadata in Foundation.targets is opt-in. The application template owns its
output type and composition; the libraries own the shared contracts and MAF
adapters. The RC.1 executable was a deterministic offline smoke. RC.2 uses a native Generic Host with dynamic composition; an explicit offline fixture is separate from application provider binding.

## Historical accepted local candidate (RC.1)

The three 0.1.0-rc.1 packages were built from M1 commit
5d98114dcfd779320ec1be7b77eee6a15ce641a9 (tree 6d7b5d1fd0f57be8607d5c406f40ce553beb2406).
Their exact SHA-256 identities, local Windows export, and evidence are recorded
in #67, comments 7527152613 and 7527337319. Keep the existing package bytes.
The template lockfile binds these bytes by NuGet content hash. Never replace
an existing package ID/version with newly packed bytes. The local packages
are not committed to Git. No public package release has been authorized.

Use the existing trusted local feed on HaMi11 and the existing MAF dependency
feed. Install HaMi.Agentic.Templates.0.1.0-rc.1.nupkg with dotnet new install.
Create a project with dotnet new hami-agentic -n MyApplication -o <new-directory>.
Restore with --locked-mode and explicit trusted sources, build Release, then
run the offline smoke. See issue #67 for the actual Windows run.

## Preparing a new package version

Use a separate clean checkout, a new empty local output feed and an isolated
CLI/package cache. Select a new version, not an already distributed version.
Use the pinned SDK (11.0.100) and the existing approved MAF dependency source.
From the repository root, restore the Foundation projects with their existing
lockfiles and the explicit trusted source. Update the package READMEs with
the actual version/source revision before packing. Pack both Foundation
projects in Release using the opt-in targets:

    dotnet pack src/HaMi.Agentic/HaMi.Agentic.csproj -c Release --no-restore -o <new-feed> -p:DirectoryBuildTargetsPath=<absolute-root>/packaging/Foundation.targets -p:Version=<new-version> -p:RepositoryCommit=<source-commit> -p:GenerateDocumentationFile=true -p:TreatWarningsAsErrors=true
    dotnet pack src/HaMi.Agentic.Maf/HaMi.Agentic.Maf.csproj -c Release --no-restore -o <new-feed> -p:DirectoryBuildTargetsPath=<absolute-root>/packaging/Foundation.targets -p:Version=<new-version> -p:RepositoryCommit=<source-commit> -p:GenerateDocumentationFile=true -p:TreatWarningsAsErrors=true

Update the
two exact PackageReferences in templates/content/AgenticStarter.csproj and
the template version and README metadata together. Regenerate its
packages.lock.json against the new Foundation feed and existing MAF feed.
Verify the unchanged third-party dependency versions and content hashes
unless a dependency upgrade is separately authorized. Remove transient build
output. Restore and pack templates/HaMi.Agentic.Templates.csproj into the new
feed. Install the resulting template package into an isolated CLI home,
generate a separate project, perform locked restore/build/offline smoke, and
verify package contents, licenses, XML docs, and package/lockfile identity.
Keep the exact nupkg artifacts and their SHA-256 manifest with release evidence.
No automatic package publication. NuGetAudit may be disabled only for an
explicitly offline proof; this is not a vulnerability or signature review.

Do not copy the shared library sources into generated applications. Use the existing M2 composition mechanism; do not duplicate it or add a new generic output schema system.

## RC.2 – M2-enabled template

Use the M2 developer commit 6fcfc14c50b50eff59adb48fb5cd187c76b0aa83
(tree 9839aba6e41b4da9667fdb60b99e30ed5eaace3a) as Foundation source.
Use the existing MAF and declarative dependencies from its locked graph.
Pack Core and Maf as 0.1.0-rc.2; template version and fixed references must match.
The RC.2 lockfile binds the exact generated packages. Do not repack the same ID/version
into an existing feed. Install the exact template package and generate in a separate
directory. The generated application requires the native .NET 11 ASP.NET Core shared
framework for Generic Host (no web server).
Run the black-box acceptance against the generated Release binary using
`templates/acceptance/verify.py --dotnet <dotnet-path> --app <generated-dll> --work <new-directory> --nuget-config <trusted-config>`.
The acceptance module is built separately against the packaged Core contract.
All provider responses are offline scripted fixtures. See #70 for real provider evidence
and #73 for the package identities and cross-platform acceptance.
