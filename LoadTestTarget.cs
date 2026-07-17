using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace FunctionApp;

/// <summary>
/// An anonymous HTTP endpoint designed as a target for load testing.
/// Supports optional query parameters to shape the work it does per request:
///   delayMs    - artificial async delay in milliseconds (simulates I/O latency). Default 0, max 60000.
///   cpuMs      - approximate busy-CPU time in milliseconds (simulates compute). Default 0, max 10000.
///   payloadKb  - size of the response body in KiB (simulates larger responses). Default 0, max 1024.
/// Example: GET /api/loadtest?delayMs=100&amp;cpuMs=25&amp;payloadKb=8
/// </summary>
public class LoadTestTarget
{
    private readonly ILogger<LoadTestTarget> _logger;

    public LoadTestTarget(ILogger<LoadTestTarget> logger)
    {
        _logger = logger;
    }

    [Function("LoadTest")]
    public async Task<IActionResult> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "post", Route = "loadtest")] HttpRequest req)
    {
        var stopwatch = Stopwatch.StartNew();

        int delayMs = ClampQueryInt(req, "delayMs", defaultValue: 0, min: 0, max: 60_000);
        int cpuMs = ClampQueryInt(req, "cpuMs", defaultValue: 0, min: 0, max: 10_000);
        int payloadKb = ClampQueryInt(req, "payloadKb", defaultValue: 0, min: 0, max: 1_024);

        // Simulate I/O-bound latency.
        if (delayMs > 0)
        {
            await Task.Delay(delayMs);
        }

        // Simulate CPU-bound work by busy-spinning for the requested duration.
        long checksum = 0;
        if (cpuMs > 0)
        {
            var cpuSpin = Stopwatch.StartNew();
            while (cpuSpin.ElapsedMilliseconds < cpuMs)
            {
                for (int i = 0; i < 10_000; i++)
                {
                    checksum += i * i;
                }
            }
        }

        stopwatch.Stop();

        _logger.LogInformation(
            "LoadTest handled: delayMs={DelayMs} cpuMs={CpuMs} payloadKb={PayloadKb} elapsedMs={ElapsedMs}",
            delayMs, cpuMs, payloadKb, stopwatch.ElapsedMilliseconds);

        var result = new
        {
            status = "ok",
            machineName = Environment.MachineName,
            timestampUtc = DateTimeOffset.UtcNow,
            requested = new { delayMs, cpuMs, payloadKb },
            elapsedMs = stopwatch.ElapsedMilliseconds,
            checksum,
            padding = payloadKb > 0 ? new string('x', payloadKb * 1024) : null
        };

        return new OkObjectResult(result);
    }

    private static int ClampQueryInt(HttpRequest req, string key, int defaultValue, int min, int max)
    {
        if (req.Query.TryGetValue(key, out var raw) && int.TryParse(raw, out var value))
        {
            return Math.Clamp(value, min, max);
        }

        return defaultValue;
    }
}
