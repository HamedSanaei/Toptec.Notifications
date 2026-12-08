using Xunit;

namespace Toptec.Notifications.IntegrationTests;

/// <summary>
/// Marks tests requiring a real SQL Server instance.
/// </summary>
/// <remarks>
/// Tests are skipped when the dedicated connection-string environment variable is absent.
/// </remarks>
public sealed class SqlServerFactAttribute : FactAttribute
{
    /// <summary>
    /// Configures the test's skip reason if no SQL Server connection is configured.
    /// </summary>
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(
            Environment.GetEnvironmentVariable("TOPTEC_NOTIFICATIONS_TEST_CONNECTION_STRING")))
        {
            Skip = "Set TOPTEC_NOTIFICATIONS_TEST_CONNECTION_STRING to run SQL Server integration tests.";
        }
    }
}
