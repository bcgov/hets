using System;

namespace HetsApi.HealthChecks
{
    public static class HealthCheckDefaults
    {
        /// <summary>The app can't do its job without this dependency, so /health/ready reports it.</summary>
        public const string Ready = "ready";

        /// <summary>Included in /health/components for the public status page.</summary>
        public const string Component = "component";

        /// <summary>The whole app is out of service when this component fails, not only one feature.</summary>
        public const string Critical = "critical";

        /// <summary>Shorter than the 5 second probe timeout, so a hung dependency is reported instead of timing out the probe.</summary>
        public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(4);

        /// <summary>For checks that only feed the status page. No probe waits for them, and a slow service is not a failed one.</summary>
        public static readonly TimeSpan ComponentTimeout = TimeSpan.FromSeconds(10);
    }
}
