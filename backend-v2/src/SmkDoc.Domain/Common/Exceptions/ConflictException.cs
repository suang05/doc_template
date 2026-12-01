namespace SmkDoc.Domain.Common.Exceptions;

public sealed class ConflictException(
    string message,
    string errorCode = ErrorCodes.ResourceConflict,
    Exception? innerException = null)
    : DomainException(message, errorCode, innerException)
{
    public static ConflictException DuplicateSlug(string slug) =>
        new($"A resource with slug '{slug}' already exists.", ErrorCodes.DuplicateSlug);

    public static ConflictException DuplicateDocumentRef(string documentRef) =>
        new($"A document with reference '{documentRef}' already exists.", ErrorCodes.DuplicateDocumentRef);

    public static ConflictException IdempotencyInProgress(string idempotencyKey) =>
        new($"Request with Idempotency-Key '{idempotencyKey}' is currently in progress.", ErrorCodes.IdempotencyInProgress);

    public static ConflictException FromUniqueConstraint(string? constraintName, Exception innerException)
    {
        var (code, msg) = constraintName switch
        {
            "uq_tenants_slug" or "uq_templates_tenant_id_slug" or "uq_fonts_tenant_id_slug" =>
                (ErrorCodes.DuplicateSlug, "A resource with the same slug already exists."),
            "uq_documents_tenant_id_document_ref" =>
                (ErrorCodes.DuplicateDocumentRef, "A document with the same reference already exists."),
            _ => (ErrorCodes.ResourceConflict, "A resource with the same unique identifier already exists."),
        };

        return new ConflictException(msg, code, innerException);
    }
}
