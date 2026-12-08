using System.Reflection;
using Xunit;

namespace Toptec.Notifications.ClientSdk.Tests;

/// <summary>
/// Checks that the assemblies expected by this test project can be loaded on the target framework.
/// </summary>
public sealed class ProjectStructureSmokeTests
{
    /// <summary>
    /// Verifies that client sdk assembly can be loaded.
    /// </summary>
    [Fact]
    public void Client_sdk_assembly_can_be_loaded()
    {
        var assembly = Assembly.Load(new AssemblyName("Toptec.Notifications.ClientSdk"));

        Assert.Equal("Toptec.Notifications.ClientSdk", assembly.GetName().Name);
    }
}
