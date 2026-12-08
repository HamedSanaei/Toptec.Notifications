using System.Reflection;
using Xunit;

namespace Toptec.Notifications.IntegrationTests;

public sealed class ProjectStructureSmokeTests
{
    [Theory]
    [InlineData("Toptec.Notifications.Infrastructure")]
    [InlineData("Toptec.Notifications.Hosting")]
    public void Integration_target_assemblies_can_be_loaded(string assemblyName)
    {
        var assembly = Assembly.Load(new AssemblyName(assemblyName));

        Assert.Equal(assemblyName, assembly.GetName().Name);
    }
}
