using System.Runtime.CompilerServices;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Common;

public static class Guard
{
    public static string NotNullOrWhiteSpace(
        string? value,
        int maxLength,
        [CallerArgumentExpression(nameof(value))] string paramName = "")
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw DomainValidationException.Required(paramName);
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw DomainValidationException.MaxLength(paramName, maxLength);
        }

        return trimmed;
    }

    public static string? OptionalMaxLength(
        string? value,
        int maxLength,
        [CallerArgumentExpression(nameof(value))] string paramName = "")
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw DomainValidationException.MaxLength(paramName, maxLength);
        }

        return trimmed;
    }

    public static Guid NotEmpty(
        Guid value,
        [CallerArgumentExpression(nameof(value))] string paramName = "")
    {
        if (value == Guid.Empty)
        {
            throw DomainValidationException.Required(paramName);
        }

        return value;
    }

    public static int InRange(
        int value,
        int min,
        int max,
        [CallerArgumentExpression(nameof(value))] string paramName = "")
    {
        if (value < min || value > max)
        {
            throw DomainValidationException.OutOfRange(paramName, min, max);
        }

        return value;
    }

    public static long Positive(
        long value,
        [CallerArgumentExpression(nameof(value))] string paramName = "")
    {
        if (value <= 0)
        {
            throw DomainValidationException.OutOfRange(paramName, 1, long.MaxValue);
        }

        return value;
    }
}
