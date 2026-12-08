using System.Reflection;
using Xunit;

namespace Toptec.Notifications.IntegrationTests;

/// <summary>
/// Checks that the assemblies expected by this test project can be loaded on the target framework.
/// </summary>
public sealed class ProjectStructureSmokeTests
{
    /// <summary>
    /// Verifies that integration target assemblies can be loaded.
    /// </summary>
    /// <param name="assemblyName">Assembly name expected to load successfully.</param>
    [Theory]
    [InlineData("Toptec.Notifications.Infrastructure")]
    [InlineData("Toptec.Notifications.Hosting")]
    public void Integration_target_assemblies_can_be_loaded(string assemblyName)
    {
        var assembly = Assembly.Load(new AssemblyName(assemblyName));

        Assert.Equal(assemblyName, assembly.GetName().Name);
    }
}
