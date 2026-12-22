using System;

namespace HetsApi.HealthChecks
{
    public static class HealthCheckDefaults
    {
        /// <summary>The app can't do its job without this dependency, so /health/ready reports it.</summary>
        public const string Ready = "ready";

        /// <summary>Shorter than the 5 second probe timeout, so a hung dependency is reported instead of timing out the probe.</summary>
        public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(4);
    }
}
