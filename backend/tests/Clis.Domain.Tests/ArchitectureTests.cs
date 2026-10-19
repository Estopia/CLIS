using System.Xml.Linq;

namespace Clis.Domain.Tests;

public sealed class ArchitectureTests
{
    [Theory]
    [InlineData("src/Clis.Domain", "")]
    [InlineData("src/Clis.Contracts", "")]
    [InlineData("src/Clis.Application", "Clis.Domain")]
    [InlineData("src/Clis.Infrastructure", "Clis.Application,Clis.Domain")]
    [InlineData("src/Clis.Api", "Clis.Application,Clis.Contracts,Clis.Infrastructure")]
    [InlineData("src/Clis.Worker", "Clis.Application,Clis.Infrastructure")]
    [InlineData("tools/Clis.AnalyzerSimulator", "")]
    public void Declared_project_references_follow_the_dependency_graph(string project, string expected)
    {
        var document = LoadProject(project);
        var actual = document.Descendants("ProjectReference")
            .Select(reference => Path.GetFileNameWithoutExtension(reference.Attribute("Include")?.Value))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(expected.Split(',', StringSplitOptions.RemoveEmptyEntries), actual);
        Assert.Empty(document.Descendants("Reference"));
    }

    [Theory]
    [InlineData("src/Clis.Domain")]
    [InlineData("src/Clis.Application")]
    [InlineData("src/Clis.Contracts")]
    [InlineData("tools/Clis.AnalyzerSimulator")]
    public void Core_and_simulator_projects_have_no_infrastructure_packages_or_framework_references(string project)
    {
        var document = LoadProject(project);

        Assert.Empty(document.Descendants("PackageReference"));
        Assert.Empty(document.Descendants("FrameworkReference"));
        Assert.Equal("Microsoft.NET.Sdk", document.Root?.Attribute("Sdk")?.Value);
    }

    [Fact]
    public void Shared_build_configuration_cannot_inject_undeclared_dependencies()
    {
        foreach (var name in new[] { "Directory.Build.props", "Directory.Packages.props" })
        {
            var document = XDocument.Load(Path.Combine(BackendRoot(), name));
            Assert.Empty(document.Descendants("ProjectReference"));
            Assert.Empty(document.Descendants("PackageReference"));
            Assert.Empty(document.Descendants("FrameworkReference"));
        }
    }

    private static XDocument LoadProject(string project) =>
        XDocument.Load(Path.Combine(BackendRoot(), project, $"{Path.GetFileName(project)}.csproj"));

    private static string BackendRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "CLIS.sln")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("The backend solution root could not be located.");
    }
}
