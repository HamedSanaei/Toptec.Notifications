using Microsoft.Extensions.DependencyInjection;
using Toptec.Notifications.ClientSdk.Abstractions;
using Toptec.Notifications.ClientSdk.DependencyInjection;
using Toptec.Notifications.ClientSdk.Models;
using Toptec.Notifications.ClientSdk.Publishing;
using Xunit;

namespace Toptec.Notifications.ClientSdk.Tests;

/// <summary>
/// Verifies ClientSdk registration, duplicate protection and local option validation without database access.
/// </summary>
public sealed class PublisherRegistrationTests
{
    /// <summary>
    /// Verifies that addToptecNotifications registers the publisher without opening a connection.
    /// </summary>
    [Fact]
    public void AddToptecNotifications_registers_the_publisher_without_opening_a_connection()
    {
        var services = new ServiceCollection();

        var builder = services.AddToptecNotifications(options =>
        {
            options.SourceSystem = "IntegrationConsumer";
            options.ConnectionString =
                "Server=(localdb)\\MSSQLLocalDB;Database=Notifications;Integrated Security=true";
            options.Enqueue.Timeout = TimeSpan.FromSeconds(5);
        });

        Assert.Same(services, builder.Services);
        Assert.Contains(
            services,
            descriptor => descriptor.ServiceType == typeof(INotificationPublisher)
                && descriptor.ImplementationType == typeof(SqlNotificationPublisher));
        Assert.Contains(
            services,
            descriptor => descriptor.ServiceType == typeof(NotificationsOptions));
    }

    /// <summary>
    /// Verifies that addToptecNotifications rejects duplicate registration.
    /// </summary>
    [Fact]
    public void AddToptecNotifications_rejects_duplicate_registration()
    {
        var services = new ServiceCollection();

        services.AddToptecNotifications(options =>
        {
            options.SourceSystem = "IntegrationConsumer";
            options.ConnectionString =
                "Server=(localdb)\\MSSQLLocalDB;Database=Notifications;Integrated Security=true";
        });

        Assert.Throws<InvalidOperationException>(() =>
            services.AddToptecNotifications(options =>
            {
                options.SourceSystem = "IntegrationConsumer";
                options.ConnectionString =
                    "Server=(localdb)\\MSSQLLocalDB;Database=Notifications;Integrated Security=true";
            }));
    }

    /// <summary>
    /// Verifies that addToptecNotifications requires source system and connection string.
    /// </summary>
    [Fact]
    public void AddToptecNotifications_requires_source_system_and_connection_string()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentException>(() =>
            services.AddToptecNotifications(_ => { }));
    }

    /// <summary>
    /// Verifies that addToptecNotifications rejects a non positive enqueue timeout.
    /// </summary>
    [Fact]
    public void AddToptecNotifications_rejects_a_non_positive_enqueue_timeout()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            services.AddToptecNotifications(options =>
            {
                options.SourceSystem = "IntegrationConsumer";
                options.ConnectionString =
                    "Server=(localdb)\\MSSQLLocalDB;Database=Notifications;Integrated Security=true";
                options.Enqueue.Timeout = TimeSpan.Zero;
            }));
    }
}
