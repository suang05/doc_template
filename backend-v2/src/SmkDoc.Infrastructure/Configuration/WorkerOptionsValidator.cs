using Microsoft.Extensions.Options;

namespace SmkDoc.Infrastructure.Configuration;

public sealed class WorkerOptionsValidator : IValidateOptions<WorkerOptions>
{
    private static readonly HashSet<string> AllowedRoles = new(StringComparer.Ordinal)
    {
        "BatchJobProcessor",
        "OutboxRelay",
        "RetentionCleanup",
    };

    public ValidateOptionsResult Validate(string? name, WorkerOptions options)
    {
        var invalid = options.EnabledRoles
            .Where(r => !AllowedRoles.Contains(r))
            .ToList();

        return invalid.Count > 0
            ? ValidateOptionsResult.Fail(
                $"Worker:EnabledRoles contains unsupported role(s): {string.Join(", ", invalid)}. Allowed: BatchJobProcessor, OutboxRelay, RetentionCleanup.")
            : ValidateOptionsResult.Success;
    }
}
