using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Infrastructure.Configuration;

public sealed class MinioOptions
{
    public const string SectionName = "Minio";

    [Required]
    public string Endpoint { get; init; } = string.Empty;

    [Required]
    public string AccessKey { get; init; } = string.Empty;

    [Required]
    public string SecretKey { get; init; } = string.Empty;

    [Required]
    public string BucketName { get; init; } = "smk-artifacts";

    public bool UseSsl { get; init; }
}
