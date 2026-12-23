using HetsApi.HealthChecks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Prometheus;

namespace HetsApi.Observability
{
    public static class MetricsExtensions
    {
        /// <summary>
        /// Checks the dependencies every minute and serves the results at /metrics. It uses its own port because the API's
        /// port has a public route.
        /// </summary>
        public static void AddHetsMetrics(this IServiceCollection services, IConfiguration config)
        {
            Metrics.SuppressDefaultMetrics(new SuppressDefaultMetricOptions { SuppressEventCounters = true, SuppressMeters = true });

            services.AddHostedService<DependencyMonitor>();
            services.AddMetricServer(options => options.Port = config.GetValue<ushort>("Metrics:Port", 9464));
        }
    }
}
