using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace SmkDoc.Infrastructure.Observability;

public static class PlatformTelemetry
{
    public const string ActivitySourceName = "SmkDoc.Platform";
    public const string MeterName = "SmkDoc.Metrics";

    public static ActivitySource ActivitySource { get; } = new(ActivitySourceName);

    public static Meter Meter { get; } = new(MeterName);

    public static Histogram<double> DocumentRenderDurationMs { get; } =
        Meter.CreateHistogram<double>("smk.document.render.duration", unit: "ms", description: "Document render duration in milliseconds.");

    public static Counter<long> DocumentRenderCount { get; } =
        Meter.CreateCounter<long>("smk.document.render.count", description: "Total documents rendered.");

    public static Counter<long> QueueJobsClaimed { get; } =
        Meter.CreateCounter<long>("smk.queue.jobs.claimed", description: "Total batch document jobs claimed by workers.");
}
