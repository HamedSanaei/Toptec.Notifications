using System.Xml.Linq;
using Xunit;

namespace Toptec.Notifications.ArchitectureTests;

public sealed class DependencyRulesTests
{
    private static readonly string[] ProjectNames =
    [
        "Toptec.Notifications.Domain",
        "Toptec.Notifications.Application",
        "Toptec.Notifications.Infrastructure",
        "Toptec.Notifications.Hosting",
        "Toptec.Notifications.ClientSdk"
    ];

    [Fact]
    public void Domain_has_no_project_references()
    {
        AssertProjectReferences("Toptec.Notifications.Domain");
    }

    [Fact]
    public void Domain_has_no_NuGet_package_references()
    {
        Assert.Empty(ReadPackageReferences("Toptec.Notifications.Domain"));
    }

    [Fact]
    public void Application_depends_only_on_domain()
    {
        AssertProjectReferences(
            "Toptec.Notifications.Application",
            "Toptec.Notifications.Domain");
    }

    [Fact]
    public void Infrastructure_depends_only_on_application_and_domain()
    {
        AssertProjectReferences(
            "Toptec.Notifications.Infrastructure",
            "Toptec.Notifications.Application",
            "Toptec.Notifications.Domain");
    }

    [Fact]
    public void Client_sdk_depends_only_on_domain()
    {
        AssertProjectReferences(
            "Toptec.Notifications.ClientSdk",
            "Toptec.Notifications.Domain");
    }

    [Fact]
    public void Hosting_is_the_composition_boundary()
    {
        AssertProjectReferences(
            "Toptec.Notifications.Hosting",
            "Toptec.Notifications.Application",
            "Toptec.Notifications.ClientSdk",
            "Toptec.Notifications.Infrastructure");
    }

    [Fact]
    public void Solution_project_references_are_acyclic()
    {
        var graph = ProjectNames.ToDictionary(
            name => name,
            name => ReadProjectReferences(name),
            StringComparer.Ordinal);

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);

        bool Visit(string project)
        {
            if (visiting.Contains(project))
            {
                return false;
            }

            if (!visited.Add(project))
            {
                return true;
            }

            visiting.Add(project);

            foreach (var dependency in graph[project])
            {
                if (!Visit(dependency))
                {
                    return false;
                }
            }

            visiting.Remove(project);
            return true;
        }

        Assert.All(ProjectNames, project => Assert.True(Visit(project)));
    }

    [Theory]
    [InlineData("Toptec.Notifications.Domain")]
    [InlineData("Toptec.Notifications.Application")]
    public void Core_projects_do_not_reference_infrastructure_or_host_specific_packages(
        string projectName)
    {
        var packageReferences = ReadPackageReferences(projectName);

        Assert.DoesNotContain(
            packageReferences,
            package => package.StartsWith(
                "Microsoft.EntityFrameworkCore",
                StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            packageReferences,
            package => package.Equals(
                "Telegram.Bot",
                StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            packageReferences,
            package => package.StartsWith(
                "Microsoft.AspNetCore",
                StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            packageReferences,
            package => package.Contains(
                "IdentityServer",
                StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            packageReferences,
            package => package.Contains(
                "Insurance",
                StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Client_sdk_does_not_reference_ef_core_or_telegram()
    {
        var packageReferences = ReadPackageReferences("Toptec.Notifications.ClientSdk");

        Assert.DoesNotContain(
            packageReferences,
            package => package.StartsWith(
                "Microsoft.EntityFrameworkCore",
                StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            packageReferences,
            package => package.Equals(
                "Telegram.Bot",
                StringComparison.OrdinalIgnoreCase));
    }

    private static void AssertProjectReferences(
        string projectName,
        params string[] expected)
    {
        var actual = ReadProjectReferences(projectName);

        Assert.Equal(
            expected.OrderBy(value => value, StringComparer.Ordinal),
            actual.OrderBy(value => value, StringComparer.Ordinal));
    }

    private static string[] ReadProjectReferences(string projectName)
    {
        return LoadProject(projectName)
            .Descendants("ProjectReference")
            .Select(element => (string?)element.Attribute("Include"))
            .Where(include => !string.IsNullOrWhiteSpace(include))
            .Select(include => include!.Replace('\\', '/'))
            .Select(include => include.Split('/').Last())
            .Select(Path.GetFileNameWithoutExtension)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!)
            .ToArray();
    }

    private static string[] ReadPackageReferences(string projectName)
    {
        return LoadProject(projectName)
            .Descendants("PackageReference")
            .Select(element => (string?)element.Attribute("Include"))
            .Where(include => !string.IsNullOrWhiteSpace(include))
            .Select(include => include!)
            .ToArray();
    }

    private static XDocument LoadProject(string projectName)
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "ProjectFiles",
            $"{projectName}.csproj");

        return XDocument.Load(path);
    }
}
