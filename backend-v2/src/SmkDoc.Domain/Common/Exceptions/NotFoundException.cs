namespace SmkDoc.Domain.Common.Exceptions;

public sealed class NotFoundException(string message)
    : DomainException(message, ErrorCodes.NotFound)
{
    public static NotFoundException For<TResource>(object id) =>
        new($"Resource '{id}' was not found ({typeof(TResource).Name}).");
}
