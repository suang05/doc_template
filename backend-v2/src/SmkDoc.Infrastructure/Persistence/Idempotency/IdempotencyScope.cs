using System.Text.Json;
using SmkDoc.Application.Common.Interfaces;

namespace SmkDoc.Infrastructure.Persistence.Idempotency;

public sealed class IdempotencyScope(JsonSerializerOptions jsonOptions) : IIdempotencyScope
{
    public Guid? ActiveRecordId { get; private set; }

    public string? SerializedResponseJson { get; private set; }

    public void BindActiveRecord(Guid recordId)
    {
        ActiveRecordId = recordId;
        SerializedResponseJson = null;
    }

    public void SetResponse<T>(T response) =>
        SerializedResponseJson = JsonSerializer.Serialize(response, jsonOptions);

    public void Clear()
    {
        ActiveRecordId = null;
        SerializedResponseJson = null;
    }
}
