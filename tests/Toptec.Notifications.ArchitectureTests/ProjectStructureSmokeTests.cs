using System.Reflection;
using Xunit;

namespace Toptec.Notifications.ArchitectureTests;

public sealed class ProjectStructureSmokeTests
{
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
