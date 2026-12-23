# Health endpoints

| Endpoint | Use it for | On failure |
| --- | --- | --- |
| `/health/live` | API liveness and startup probes. Runs no dependency checks. | No response |
| `/health/ready` | API readiness probe and uptime monitoring. Checks the database. | 503 |
| `/health/components` | The public status page. | 200, with the failure in the body |
| `/healthz` on the API | Existing deployments only. Remove it once the probes use the endpoints above. | 200, with the failure in the body |
| `/healthz` on the client | The client pod's own probes. It doesn't check the API. | No response |

The client exposes `/health/ready` and `/health/components` publicly, for example `https://hets.th.gov.bc.ca/health/ready`. It returns
404 for the other `/health/` paths.

## Components

`/health/components` returns `operational`, `degraded` or `outage` for each component. The checks run once a minute.

```json
{
  "status": "degraded",
  "checkedAt": "2026-12-22T19:00:00+00:00",
  "components": [
    { "name": "database", "status": "operational" },
    { "name": "sign-in", "status": "operational" },
    { "name": "background-jobs", "status": "degraded" }
  ]
}
```

| Component | What is checked |
| --- | --- |
| `database` | A query succeeds. Critical. |
| `sign-in` | SSO serves the realm's OpenID configuration. Critical. It doesn't sign in, so it can't detect an IDIR or BCeID outage. |
| `background-jobs` | A Hangfire server is running, no job has waited over an hour to start, and no job failed in the last 24 hours. |

A failed job stops counting when someone retries it successfully or deletes it in the Hangfire dashboard. An annual rollover that
stops early because of missing data counts as a success, because the job doesn't fail.

The overall status is `outage` when a critical component is out, and `degraded` when any other component has a problem.
A monitor must read `status` in the body, and treat an error or no response as an outage.

## Metrics

The API serves Prometheus metrics at `/metrics` on port 9464, which has no public route. Set `Metrics__Port` to change it.

| Metric | Meaning |
| --- | --- |
| `app_dependency_status{app,dependency,critical}` | 1 is working, 0.5 is partly working, 0 is failing |
| `app_dependency_check_duration_seconds{app,dependency}` | How long the last check took |
| `app_dependency_last_check_timestamp_seconds{app}` | When the checks last ran. If it stops moving, the statuses are out of date |
| `app_sign_in_failures_total{app,reason}` | Requests the API rejected because of the sign-in: `expired_token`, `invalid_token`, `unknown_user`, or `error` when the API couldn't check it |
| `http_requests_received_total`, `http_request_duration_seconds` | Requests by controller, action and status code |

A wrong password at the IDIR or BCeID sign-in page never reaches the API, so it isn't counted.

To find out why a dependency is failing, search the API logs for `Health check <name>`.
