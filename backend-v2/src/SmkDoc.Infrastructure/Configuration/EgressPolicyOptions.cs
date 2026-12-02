using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Infrastructure.Configuration;

public sealed class EgressPolicyOptions
{
    public const string SectionName = "Security:Egress";

    public bool AllowPrivateNetworkInDev { get; init; }

    [Range(1, 10_000)]
    public int MaxDatasetRows { get; init; } = 10_000;
}
