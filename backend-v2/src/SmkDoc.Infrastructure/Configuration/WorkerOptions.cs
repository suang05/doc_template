using System.Collections.ObjectModel;
using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Infrastructure.Configuration;

public sealed class WorkerOptions
{
    public const string SectionName = "Worker";

    private static readonly string[] DefaultRoles =
    [
        "BatchJobProcessor",
        "OutboxRelay",
        "RetentionCleanup",
    ];

    public Collection<string> EnabledRoles { get; } = [];

    [Range(1, 64)]
    public int MaxConcurrentJobs { get; init; } = 4;

    [Range(15, 300)]
    public int LeaseDurationSeconds { get; init; } = 60;

    public IReadOnlyList<string> EffectiveRoles =>
        EnabledRoles.Count > 0 ? EnabledRoles : DefaultRoles;
}
