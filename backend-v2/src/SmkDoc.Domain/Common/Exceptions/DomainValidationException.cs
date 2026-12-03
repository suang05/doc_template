using System.Globalization;

namespace SmkDoc.Domain.Common.Exceptions;

public sealed class DomainValidationException : DomainException
{
    public DomainValidationException(
        string message,
        string errorCode,
        IReadOnlyList<FieldValidationError> errors)
        : base(message, errorCode)
    {
        Errors = errors;
    }

    public DomainValidationException(string message, string errorCode)
        : this(message, errorCode, [new FieldValidationError("/", errorCode, message)])
    {
    }

    public IReadOnlyList<FieldValidationError> Errors { get; }

    public static DomainValidationException Required(string fieldName)
    {
        var pointer = ToJsonPointer(fieldName);
        return new DomainValidationException(
            $"Field '{fieldName}' is required.",
            ErrorCodes.ValidationFailed,
            [new FieldValidationError(pointer, "REQUIRED", $"Field '{fieldName}' is required.")]);
    }

    public static DomainValidationException MaxLength(string fieldName, int maxLength)
    {
        var pointer = ToJsonPointer(fieldName);
        var detail = string.Create(CultureInfo.InvariantCulture, $"Field '{fieldName}' must not exceed {maxLength} characters.");
        return new DomainValidationException(
            detail,
            ErrorCodes.ValidationFailed,
            [new FieldValidationError(pointer, "MAX_LENGTH", detail)]);
    }

    public static DomainValidationException OutOfRange(string fieldName, long min, long max)
    {
        var pointer = ToJsonPointer(fieldName);
        var detail = string.Create(CultureInfo.InvariantCulture, $"Field '{fieldName}' must be between {min} and {max}.");
        return new DomainValidationException(
            detail,
            ErrorCodes.ValidationFailed,
            [new FieldValidationError(pointer, "OUT_OF_RANGE", detail)]);
    }

    public static DomainValidationException InvalidFormat(string fieldName, string? rejectedValue)
    {
        var pointer = ToJsonPointer(fieldName);
        var detail = $"Field '{fieldName}' has an invalid format ('{rejectedValue}').";
        return new DomainValidationException(
            detail,
            ErrorCodes.ValidationFailed,
            [new FieldValidationError(pointer, "INVALID_FORMAT", detail)]);
    }

    public static DomainValidationException UnsupportedFormat(string format) =>
        new(
            $"Unsupported format '{format}'.",
            ErrorCodes.UnsupportedFormat,
            [new FieldValidationError("/format", ErrorCodes.UnsupportedFormat, $"Format '{format}' is not supported.")]);

    public static DomainValidationException IdempotencyKeyReused(string idempotencyKey) =>
        new(
            $"Idempotency-Key '{idempotencyKey}' was already used with a different request payload.",
            ErrorCodes.IdempotencyKeyReused,
            [new FieldValidationError("/headers/idempotency-key", ErrorCodes.IdempotencyKeyReused, "Payload fingerprint does not match the original request.")]);

    public static DomainValidationException FromErrors(
        string message,
        IReadOnlyList<FieldValidationError> errors,
        string errorCode = ErrorCodes.ValidationFailed) =>
        new(message, errorCode, errors);

    private static string ToJsonPointer(string fieldName)
    {
        if (string.IsNullOrWhiteSpace(fieldName))
        {
            return "/";
        }

        var segment = fieldName.Contains('.', StringComparison.Ordinal)
            ? fieldName[(fieldName.LastIndexOf('.') + 1)..]
            : fieldName;
        return "/" + char.ToLowerInvariant(segment[0]) + segment[1..];
    }
}
