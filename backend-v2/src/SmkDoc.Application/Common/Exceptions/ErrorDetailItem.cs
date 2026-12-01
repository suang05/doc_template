using System.Text.Json.Serialization;

namespace SmkDoc.Application.Common.Exceptions;

public sealed record ErrorDetailItem(
    [property: JsonPropertyName("pointer")] string JsonPointer,
    string Code,
    string Detail);
