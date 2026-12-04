namespace IMS.Core.Exceptions;

/// <summary>
/// Thrown when a business rule is violated. The message is safe to show to the user.
/// </summary>
public class BusinessException : Exception
{
    public BusinessException(string message)
        : base(message)
    {
    }

    public BusinessException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
