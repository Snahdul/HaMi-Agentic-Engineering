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
Use the SDK resolved by the repository global.json (including latestPatch roll-forward) and the existing approved MAF dependency source.
From the repository root, restore the Foundation projects with their existing
lockfiles and the explicit trusted source. Update the package READMEs with
the actual version/source revision before packing. Pack both Foundation
projects in Release using the opt-in targets:

    dotnet pack src/HaMi.Agentic/HaMi.Agentic.csproj -c Release --no-restore -o <new-feed> -p:DirectoryBuildTargetsPath=<absolute-root>/packaging/Foundation.targets -p:Version=<new-version> -p:RepositoryCommit=<source-commit> -p:GenerateDocumentationFile=true -p:TreatWarningsAsErrors=true
    dotnet pack src/HaMi.Agentic.Maf/HaMi.Agentic.Maf.csproj -c Release --no-restore -o <new-feed> -p:DirectoryBuildTargetsPath=<absolute-root>/packaging/Foundation.targets -p:Version=<new-version> -p:RepositoryCommit=<source-commit> -p:GenerateDocumentationFile=true -p:TreatWarningsAsErrors=true

Update the
two exact Foundation PackageVersion entries in templates/content/Directory.Packages.props (RC.5 onward) and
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


## RC.3 – local Foundation package after #76

The three 0.1.0-rc.3 packages already exist and are consumed by HaMi Knowledge.
They bind accepted source revision b14a8dd6342630796737122d618f3dc4d319fc82,
tree 83528c435fd3e697df27953af9282e8fb096f22f. See #76 comment
7551710382 for their exact SHA-256 identities. Do not repack or overwrite them.

## RC.4 – authorized context provision

Use accepted source revision f313aab42de42180cb2d24908bccb65f386eadbc,
tree d029efeafd85d71ec3e2721478c889c189ab4b38, including #78 (PR #81).
All three packages and the template's exact references must use 0.1.0-rc.4.
Keep the existing third-party dependencies and content hashes unchanged.
Use a fresh feed/cache and retain the exact archives and matching lockfile.
The packaged #78 context-boundary probes and existing template acceptance
verify this candidate; the separate HaMi11 live evidence remains valid for
the unchanged product source. See #82 for the candidate and approval.
No package publication is implied.


## RC.5 – .NET 11 dependency alignment (#86)

Accepted base 3cd9415c6a8be868e61b8b70f7eb364575955130
(tree b2dd3ceb057aa1401e07086d99269f711d757c4f). Source contracts and
C# implementation remain unchanged. The candidate uses MAF 1.29.0,
Declarative 1.29.0-rc1 and MEAI 11.1.0. Repository CPM deliberately pins
nine transitive dependencies to export the verified coherent graph through
the Maf package. Core has no external package dependencies. The template
has independent CPM with exact 0.1.0-rc.5 Foundation versions. The acceptance
module deliberately opts out of CPM when built separately.
DependencyModel 10.0.10 remains test-only; provider package versions and
provider-specific completion/schema behavior remain consumer concerns.
Use the approved package closure and new empty feed; preserve all RC.4 bytes.
Pass RepositoryCommit explicitly for all three packages and bind the actual
candidate tree/patch and package hashes in the acceptance evidence.
No publication is implied.


## RC.6 – application template only (#85)

Base 35d884002ed737cc7b51902c50cc9d73d4eb3502, tree
a4b068b3d8a01ff68d21e32b49183ff9448c30b2. The public application host adds a
caller-owned cancellation token and links it to native host stopping.
The Core and Maf packages, their source and exact 0.1.0-rc.5 bytes are unchanged.
The template has a separate version 0.1.0-rc.6; do not repack the libraries or
change the existing template CPM and lockfile. Pack only the template with
explicit RepositoryCommit equal to the accepted base and bind candidate patch,
tree and archive hash in the acceptance evidence.
Use a fresh local feed and isolated CLI/cache and run
`templates/acceptance/cancellation/verify.py --dotnet <dotnet-path> --template <nupkg> --work <new-directory> --nuget-config <trusted-config>`.
The runner copies independently compiled fixtures outside repository CPM and
installs the exact package into a new CLI home. It verifies the caller-token,
host-stop, composition, processing, ownership, terminal-result and fault
boundaries with deterministic synchronization; it also runs the unchanged M3
acceptance, and native CLI SIGINT/SIGTERM on Linux. No real providers or database
operations. No publication is implied.
