namespace SmkDoc.Application.Common.Models;

public interface IIdempotentCommand
{
    string IdempotencyKey { get; }

    string PayloadFingerprint { get; }
}
