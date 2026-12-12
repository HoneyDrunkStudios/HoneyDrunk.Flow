using System.Xml.Linq;
using Xunit;

namespace HoneyDrunk.Flow.Abstractions.Tests;

/// <summary>Dependency direction of the Abstractions package (ADR-0024; invariants 149 and 156).</summary>
public sealed class DependencyTests
{
    private const string ProjectPath = "src/HoneyDrunk.Flow.Abstractions/HoneyDrunk.Flow.Abstractions.csproj";

    /// <summary>
    /// The contracts reference no HoneyDrunk assembly, and the project's only HoneyDrunk package is the
    /// build-time Standards analyzers with private assets.
    /// </summary>
    [Fact]
    public void Abstractions_references_no_HoneyDrunk_package()
    {
        var assemblies = typeof(IWorkflowEngine).Assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => name.StartsWith("HoneyDrunk.", StringComparison.Ordinal))
            .ToArray();

        Assert.Empty(assemblies);

        var project = XDocument.Load(Path.Join(RepositoryRoot.Find(), ProjectPath.Replace('/', Path.DirectorySeparatorChar)));
        var packages = project.Descendants("PackageReference")
            .Select(reference => (name: (string?)reference.Attribute("Include") ?? string.Empty, privateAssets: (string?)reference.Attribute("PrivateAssets")))
            .Where(reference => reference.name.StartsWith("HoneyDrunk.", StringComparison.Ordinal))
            .ToArray();

        (string name, string? privateAssets)[] expected = [("HoneyDrunk.Standards", "all")];
        Assert.Equal(expected, packages);
        Assert.Empty(project.Descendants("ProjectReference"));
    }
}
