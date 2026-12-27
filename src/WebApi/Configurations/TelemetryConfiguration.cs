using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using WebApi.Telemetry;

namespace WebApi.Configurations;

public static class TelemetryConfiguration
{
    extension(WebApplicationBuilder builder)
    {
        public void AddPlatformTelemetry()
        {
            var collectorEndpoint = builder.Configuration.GetTelemetry().CollectorEndpoint;
            if (collectorEndpoint == null)
            {
                throw new InvalidOperationException("Required configuration value is missing: Telemetry:CollectorEndpoint");
            }

            var serviceName = builder.Configuration.GetTelemetry().ServiceName;
            if (serviceName == null)
            {
                throw new InvalidOperationException("Required configuration value is missing: Telemetry:ServiceName");
            }

            var endpoint = new Uri(collectorEndpoint, UriKind.Absolute);

            // The Hangfire instrumentation adds and removes filters in Hangfire's process-wide
            // GlobalJobFilters, an unsynchronized list that is read whenever a job is created or run.
            // That is safe with one host per process, but not when several hosts start and stop
            // concurrently, so the integration tests switch it off.
            var hangfireInstrumentationEnabled = builder.Configuration.GetTelemetry().HangfireInstrumentationEnabled;

            var resourceBuilder = ResourceBuilder
                .CreateDefault()
                .AddService(serviceName: serviceName);

            builder.Services
                .AddOpenTelemetry()
                .ConfigureResource(resource => resource
                    .AddService(serviceName: serviceName))
                .WithTracing(tracing =>
                {
                    tracing
                        .SetResourceBuilder(resourceBuilder)
                        .AddSource(TelemetryConfig.ActivitySource.Name)
                        .AddProcessor(new GraphQlOperationNameProcessor())
                        .AddAspNetCoreInstrumentation(o => o.Filter = context => !IsHealthCheckPath(context.Request.Path))
                        .AddHttpClientInstrumentation()
                        .AddOtlpExporter(o => o.Endpoint = endpoint);

                    if (hangfireInstrumentationEnabled)
                    {
                        tracing.AddHangfireInstrumentation();
                    }
                })
                .WithMetrics(metrics =>
                {
                    metrics
                        .SetResourceBuilder(resourceBuilder)
                        .AddMeter(TelemetryConfig.Meter.Name)
                        .AddAspNetCoreInstrumentation()
                        .AddHttpClientInstrumentation()
                        .AddRuntimeInstrumentation()
                        .AddOtlpExporter(o => o.Endpoint = endpoint);

                    if (hangfireInstrumentationEnabled)
                    {
                        metrics.AddHangfireInstrumentation();
                    }
                });

            builder.Logging.AddOpenTelemetry(logging =>
            {
                logging.SetResourceBuilder(resourceBuilder);
                logging.IncludeFormattedMessage = true;
                logging.IncludeScopes = true;
                logging.ParseStateValues = true;
                logging.AddOtlpExporter(o => o.Endpoint = endpoint);
            });
        }
    }

    private static bool IsHealthCheckPath(PathString path) =>
        string.Equals(path.Value, HealthCheckConfiguration.LivenessPath, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(path.Value, HealthCheckConfiguration.ReadinessPath, StringComparison.OrdinalIgnoreCase);

    private sealed class GraphQlOperationNameProcessor : BaseProcessor<Activity>
    {
        public override void OnEnd(Activity activity)
        {
            if (activity.Kind == ActivityKind.Server && activity.GetTagItem("graphql.operation.name") is string operationName)
            {
                activity.DisplayName = operationName;
            }
        }
    }
}