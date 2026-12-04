using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Application.Tests;

[TestClass]
[TestCategory("Architecture")]
public sealed class ArchitectureTests
{
    private static readonly string App = "src/HaMi.Agentic.Application/HaMi.Agentic.Application.csproj";
    private static readonly string Agents = "src/HaMi.Agentic.Agents/HaMi.Agentic.Agents.csproj";
    private static readonly string Tests = "tests/HaMi.Agentic.Application.Tests/HaMi.Agentic.Application.Tests.csproj";
    private static readonly string Acceptance = "tests/HaMi.Agentic.Acceptance/HaMi.Agentic.Acceptance.csproj";
    private static readonly string Ollama = "tests/HaMi.Agentic.Ollama.Acceptance/HaMi.Agentic.Ollama.Acceptance.csproj";

    private static readonly Dictionary<string, string[]> ApprovedReferences = new(StringComparer.Ordinal)
    {
        [App] = [],
        [Agents] = [],
        [Tests] = [App],
        [Acceptance] = [App, Agents],
        [Ollama] = [Acceptance]
    };

    [TestMethod]
    public void Solution_ContainsExactlyTheApprovedProjects()
    {
        var root = Root();
        var solution = XDocument.Load(Path.Combine(root, "HaMi.Agentic.slnx"));
        var included = solution.Descendants("Project").Select(p => Normalize(p.Attribute("Path")!.Value));
        var actual = Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)
            .Select(p => Normalize(Path.GetRelativePath(root, p)))
            .Where(p => !p.Split('/').Any(s => s is "bin" or "obj" or ".git"));
        CollectionAssert.AreEquivalent(ApprovedReferences.Keys.ToArray(), actual.ToArray());
        CollectionAssert.AreEquivalent(ApprovedReferences.Keys.ToArray(), included.ToArray());
    }

    [TestMethod]
    public void ProjectReferences_MatchApprovedDependencyGraph()
    {
        var root = Root();
        foreach (var (project, allowed) in ApprovedReferences)
        {
            var path = Path.Combine(root, project);
            Assert.IsTrue(File.Exists(path), project);
            var actual = XDocument.Load(path).Descendants("ProjectReference")
                .Select(p => Normalize(Path.GetRelativePath(root,
                    Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, Normalize(p.Attribute("Include")!.Value))))));
            CollectionAssert.AreEquivalent(allowed, actual.ToArray(), project);
        }
    }

    [TestMethod]
    public void ProviderNeutralProjects_HaveNoOllamaPackageDependency()
    {
        var root = Root();
        foreach (var project in new[] { App, Agents, Acceptance })
        {
            var path = Path.Combine(root, project);
            Assert.IsTrue(File.Exists(path), project);
            var packages = XDocument.Load(path).Descendants("PackageReference")
                .Select(p => p.Attribute("Include")!.Value);
            Assert.IsFalse(packages.Any(IsOllama), project);
            var lockPath = Path.Combine(Path.GetDirectoryName(path)!, "packages.lock.json");
            Assert.IsTrue(File.Exists(lockPath), project);
            using var graph = System.Text.Json.JsonDocument.Parse(File.ReadAllText(lockPath));
            foreach (var target in graph.RootElement.GetProperty("dependencies").EnumerateObject())
                Assert.IsFalse(target.Value.EnumerateObject().Any(p => IsOllama(p.Name)), project);
        }
    }

    [TestMethod]
    public void AgentDefinitions_HaveOneCanonicalOwner()
    {
        var root = Root();
        var directory = Path.Combine(root, Path.GetDirectoryName(Agents)!, "Agents");
        string[] names = ["Knowledge.yaml", "Assistance.yaml", "Weather.yaml"];
        foreach (var name in names)
            Assert.IsTrue(File.Exists(Path.Combine(directory, name)), name);
        var definitions = Directory.EnumerateFiles(root, "*.yaml", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(root, "*.yml", SearchOption.AllDirectories))
            .Select(p => Normalize(Path.GetRelativePath(root, p)))
            .Where(p => !p.Split('/').Any(s => s is "bin" or "obj" or ".git"))
            .Where(p => names.Any(n => string.Equals(Path.GetFileName(p), n, StringComparison.OrdinalIgnoreCase)));
        CollectionAssert.AreEquivalent(
            names.Select(n => Normalize(Path.GetRelativePath(root, Path.Combine(directory, n)))).ToArray(),
            definitions.ToArray());
    }

    private static bool IsOllama(string name) => name.Contains("Ollama", StringComparison.OrdinalIgnoreCase);
    private static string Normalize(string path) => path.Replace('\\', '/');

    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "HaMi.Agentic.slnx")))
                return dir.FullName;
        throw new InvalidOperationException("Repository solution not found.");
    }
}
