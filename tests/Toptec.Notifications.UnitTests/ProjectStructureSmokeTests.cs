using System.Reflection;
using Xunit;

namespace Toptec.Notifications.UnitTests;

public sealed class ProjectStructureSmokeTests
{
    [Theory]
    [InlineData("Toptec.Notifications.Domain")]
    [InlineData("Toptec.Notifications.Application")]
    public void Core_assemblies_can_be_loaded(string assemblyName)
    {
        var assembly = Assembly.Load(new AssemblyName(assemblyName));

        Assert.Equal(assemblyName, assembly.GetName().Name);
    }
}
