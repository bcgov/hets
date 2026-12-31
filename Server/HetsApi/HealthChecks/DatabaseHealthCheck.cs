using System.Threading;
using System.Threading.Tasks;
using HealthChecks.NpgSql;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace HetsApi.HealthChecks
{
    /// <summary>
    /// Runs a query, and returns on time even when the database hangs. Npgsql can't be relied on to stop by itself: to cancel
    /// a query it opens another connection, which hangs too.
    /// </summary>
    public class DatabaseHealthCheck : IHealthCheck
    {
        private readonly NpgSqlHealthCheck _check;

        public DatabaseHealthCheck(string connectionString)
        {
            // The app's connection string waits 600 seconds to connect and forever for a query. These timeouts stop abandoned
            // checks from piling up.
            var builder = new NpgsqlConnectionStringBuilder(connectionString)
            {
                Timeout = 3,
                CommandTimeout = 3,
                CancellationTimeout = -1
            };

            _check = new NpgSqlHealthCheck(new NpgSqlHealthCheckOptions(builder.ConnectionString));
        }

        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            return _check.CheckHealthAsync(context, cancellationToken).WaitAsync(cancellationToken);
        }
    }
}
