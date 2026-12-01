namespace SmkDoc.Domain.Common;

public sealed record FieldValidationError(string JsonPointer, string Code, string Detail);
