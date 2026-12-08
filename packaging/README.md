# Foundation packaging and application template

The M1 source and the regular solution build remain unchanged. The packaging
metadata in Foundation.targets is opt-in. The application template owns its
output type and composition; the libraries own the shared contracts and MAF
adapters. The generated default executable is a deterministic offline smoke
test, not a production provider or domain agent.

## Accepted local candidate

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

Do not copy the shared library sources into generated applications. Do not
add a plugin loader or generic output schema system without a concrete need.
