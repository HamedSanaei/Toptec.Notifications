using System.Reflection;
using Xunit;

namespace Toptec.Notifications.ClientSdk.Tests;

public sealed class ProjectStructureSmokeTests
{
    [Fact]
    public void Client_sdk_assembly_can_be_loaded()
    {
        var assembly = Assembly.Load(new AssemblyName("Toptec.Notifications.ClientSdk"));

        Assert.Equal("Toptec.Notifications.ClientSdk", assembly.GetName().Name);
    }
}
