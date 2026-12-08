using System.Reflection;
using Xunit;

namespace Toptec.Notifications.ArchitectureTests;

/// <summary>
/// Checks that the assemblies expected by this test project can be loaded on the target framework.
/// </summary>
public sealed class ProjectStructureSmokeTests
{
    /// <summary>
    /// Verifies that solution project assemblies can be loaded.
    /// </summary>
    /// <param name="assemblyName">Assembly name expected to load successfully.</param>
    [Theory]
    [InlineData("Toptec.Notifications.Domain")]
    [InlineData("Toptec.Notifications.Application")]
    [InlineData("Toptec.Notifications.Infrastructure")]
    [InlineData("Toptec.Notifications.Hosting")]
    [InlineData("Toptec.Notifications.ClientSdk")]
    public void Solution_project_assemblies_can_be_loaded(string assemblyName)
    {
        var assembly = Assembly.Load(new AssemblyName(assemblyName));

        Assert.Equal(assemblyName, assembly.GetName().Name);
    }
}
