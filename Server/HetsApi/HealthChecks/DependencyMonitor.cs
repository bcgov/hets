using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace HetsApi.HealthChecks
{
    /// <summary>Keeps the dependency metrics current when nobody calls /health/components.</summary>
    public class DependencyMonitor : BackgroundService
    {
        /// <summary>Hangfire needs a few seconds to register its server, and until then its check reports an outage.</summary>
        private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(15);

        private readonly ComponentHealthReporter _reporter;
        private readonly ILogger<DependencyMonitor> _logger;

        public DependencyMonitor(ComponentHealthReporter reporter, ILogger<DependencyMonitor> logger)
        {
            _reporter = reporter;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Delay(StartupDelay, stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await _reporter.GetReportAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    // an exception that leaves this method would stop the API
                    _logger.LogError(ex, "The dependency checks could not run");
                }

                await Task.Delay(ComponentHealthReporter.CacheDuration, stoppingToken);
            }
        }
    }
}
