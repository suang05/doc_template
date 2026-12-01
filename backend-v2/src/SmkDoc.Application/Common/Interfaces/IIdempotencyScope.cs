namespace SmkDoc.Application.Common.Interfaces;

public interface IIdempotencyScope
{
    Guid? ActiveRecordId { get; }

    string? SerializedResponseJson { get; }

    void BindActiveRecord(Guid recordId);

    void SetResponse<T>(T response);

    void Clear();
}
