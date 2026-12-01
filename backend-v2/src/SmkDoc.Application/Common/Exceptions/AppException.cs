namespace SmkDoc.Application.Common.Exceptions;

public abstract class AppException(
    string message,
    string errorCode,
    Exception? innerException = null) : Exception(message, innerException)
{
    public string ErrorCode { get; } = errorCode;
}
