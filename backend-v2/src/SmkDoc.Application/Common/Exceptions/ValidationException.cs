using FluentValidation.Results;
using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Common.Exceptions;

public sealed class ValidationException : AppException
{
    public ValidationException(
        string message,
        IReadOnlyList<ErrorDetailItem> errors,
        string errorCode = ErrorCodes.ValidationFailed)
        : base(message, errorCode)
    {
        Errors = errors;
    }

    public IReadOnlyList<ErrorDetailItem> Errors { get; }

    public static ValidationException FromFluentFailures(IEnumerable<ValidationFailure> failures)
    {
        var items = failures
            .Select(f => new ErrorDetailItem(
                ToJsonPointer(f.PropertyName),
                string.IsNullOrWhiteSpace(f.ErrorCode) ? "INVALID_VALUE" : f.ErrorCode,
                f.ErrorMessage))
            .ToList();

        return new ValidationException("One or more validation errors occurred.", items);
    }

    private static string ToJsonPointer(string? propertyPath)
    {
        if (string.IsNullOrWhiteSpace(propertyPath))
        {
            return "/";
        }

        var segments = propertyPath.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var normalized = segments.Select(s => char.ToLowerInvariant(s[0]) + s[1..]);
        return "/" + string.Join('/', normalized);
    }
}
