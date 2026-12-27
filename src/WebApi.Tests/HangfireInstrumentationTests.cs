using Hangfire;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using WebApi.Tests.Fixture;

namespace WebApi.Tests;

/// <summary>
/// Covers the Hangfire telemetry switch. These tests run alone because the instrumentation changes
/// Hangfire's process-wide <see cref="GlobalJobFilters"/>, which is not safe while other hosts use it.
/// </summary>
[NotInParallel]
public sealed class HangfireInstrumentationTests : TestBase
{
    [Test]
    public async Task TestHost_DoesNotTouchGlobalJobFilters()
    {
        var before = InstrumentationFilters();

        _ = Factory.Server;

        await Assert.That(InstrumentationFilters().Except(before)).IsEmpty();
    }

    [Test]
    public async Task EnabledHost_RegistersInstrumentationFilters()
    {
        var before = InstrumentationFilters();

        await using var factory = Factory.Inner.WithWebHostBuilder(builder =>
            builder.UseSetting("Telemetry:HangfireInstrumentationEnabled", "true"));
        _ = factory.Server;

        await Assert.That(InstrumentationFilters().Except(before)).IsNotEmpty();
    }

    [Test]
    public async Task Instrumentation_IsEnabledByDefault()
    {
        var settings = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"))
            .Build();

        await Assert.That(settings["Telemetry:HangfireInstrumentationEnabled"]).IsEqualTo("True");
    }

    private static object[] InstrumentationFilters() => GlobalJobFilters.Filters
        .Select(filter => filter.Instance)
        .Where(filter => filter.GetType().FullName!.StartsWith("OpenTelemetry.", StringComparison.Ordinal))
        .ToArray();
}
