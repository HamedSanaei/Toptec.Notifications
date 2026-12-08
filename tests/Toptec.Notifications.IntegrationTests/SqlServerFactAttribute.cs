using Xunit;

namespace Toptec.Notifications.IntegrationTests;

public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(
            Environment.GetEnvironmentVariable("TOPTEC_NOTIFICATIONS_TEST_CONNECTION_STRING")))
        {
            Skip = "Set TOPTEC_NOTIFICATIONS_TEST_CONNECTION_STRING to run SQL Server integration tests.";
        }
    }
}
