using System.Xml.Linq;
using Xunit;

namespace Toptec.Notifications.ArchitectureTests;

/// <summary>
/// Verifies project-reference direction and technology isolation for the five library packages.
/// </summary>
/// <remarks>
/// Reads the project files copied to the test output. Fails when dependencies violate the intended composition boundary.
/// </remarks>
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

    /// <summary>
    /// Verifies that domain has no project references.
    /// </summary>
    [Fact]
    public void Domain_has_no_project_references()
    {
        AssertProjectReferences("Toptec.Notifications.Domain");
    }

    /// <summary>
    /// Verifies that domain has no NuGet package references.
    /// </summary>
    [Fact]
    public void Domain_has_no_NuGet_package_references()
    {
        Assert.Empty(ReadPackageReferences("Toptec.Notifications.Domain"));
    }

    /// <summary>
    /// Verifies that application depends only on domain.
    /// </summary>
    [Fact]
    public void Application_depends_only_on_domain()
    {
        AssertProjectReferences(
            "Toptec.Notifications.Application",
            "Toptec.Notifications.Domain");
    }

    /// <summary>
    /// Verifies that infrastructure depends only on application and domain.
    /// </summary>
    [Fact]
    public void Infrastructure_depends_only_on_application_and_domain()
    {
        AssertProjectReferences(
            "Toptec.Notifications.Infrastructure",
            "Toptec.Notifications.Application",
            "Toptec.Notifications.Domain");
    }

    /// <summary>
    /// Verifies that client sdk depends only on domain.
    /// </summary>
    [Fact]
    public void Client_sdk_depends_only_on_domain()
    {
        AssertProjectReferences(
            "Toptec.Notifications.ClientSdk",
            "Toptec.Notifications.Domain");
    }

    /// <summary>
    /// Verifies that hosting is the composition boundary.
    /// </summary>
    [Fact]
    public void Hosting_is_the_composition_boundary()
    {
        AssertProjectReferences(
            "Toptec.Notifications.Hosting",
            "Toptec.Notifications.Application",
            "Toptec.Notifications.ClientSdk",
            "Toptec.Notifications.Infrastructure");
    }

    /// <summary>
    /// Verifies that solution project references are acyclic.
    /// </summary>
    [Fact]
    public void Solution_project_references_are_acyclic()
    {
        var graph = ProjectNames.ToDictionary(
            name => name,
            name => ReadProjectReferences(name),
            StringComparer.Ordinal);

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);

        // Depth-first traversal: visiting tracks the current recursion stack, while visited prevents repeated traversal.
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

    /// <summary>
    /// Verifies that core projects do not reference infrastructure or host specific packages.
    /// </summary>
    /// <param name="projectName">Project name corresponding to a copied project file.</param>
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

    /// <summary>
    /// Verifies that client sdk does not reference ef core or telegram.
    /// </summary>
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

    /// <summary>
    /// Prevents any runtime project from adding Entity Framework Core references.
    /// </summary>
    [Fact]
    public void Runtime_projects_do_not_reference_entity_framework()
    {
        foreach (var project in ProjectNames)
        {
            Assert.DoesNotContain(ReadPackageReferences(project), package =>
                package.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// Compares actual and expected project references without depending on declaration order.
    /// </summary>
    /// <param name="projectName">Project name corresponding to a copied project file.</param>
    /// <param name="expected">Expected project-reference names, independent of declaration order.</param>
    private static void AssertProjectReferences(
        string projectName,
        params string[] expected)
    {
        var actual = ReadProjectReferences(projectName);

        Assert.Equal(
            expected.OrderBy(value => value, StringComparer.Ordinal),
            actual.OrderBy(value => value, StringComparer.Ordinal));
    }

    /// <summary>
    /// Reads normalized project names from ProjectReference entries.
    /// </summary>
    /// <param name="projectName">Project name corresponding to a copied project file.</param>
    /// <returns>An array of referenced project names, without directory paths or file extensions.</returns>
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

    /// <summary>
    /// Reads NuGet package names from the project XML.
    /// </summary>
    /// <param name="projectName">Project name corresponding to a copied project file.</param>
    /// <returns>An array of declared package identifiers.</returns>
    private static string[] ReadPackageReferences(string projectName)
    {
        return LoadProject(projectName)
            .Descendants("PackageReference")
            .Select(element => (string?)element.Attribute("Include"))
            .Where(include => !string.IsNullOrWhiteSpace(include))
            .Select(include => include!)
            .ToArray();
    }

    /// <summary>
    /// Loads the copied project file from the test output directory.
    /// </summary>
    /// <param name="projectName">Project name corresponding to a copied project file.</param>
    /// <returns>The parsed XML project document.</returns>
    private static XDocument LoadProject(string projectName)
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "ProjectFiles",
            $"{projectName}.csproj");

        return XDocument.Load(path);
    }
}
