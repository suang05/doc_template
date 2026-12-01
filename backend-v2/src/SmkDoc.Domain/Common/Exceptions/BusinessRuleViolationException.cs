namespace SmkDoc.Domain.Common.Exceptions;

public sealed class BusinessRuleViolationException(string message, string errorCode)
    : DomainException(message, errorCode);
