namespace Rental.Services;

/// <summary>A rental that is not allowed; the message is shown to the customer.</summary>
public sealed class RentalException : Exception
{
    public RentalException(string message)
        : base(message)
    {
    }

    public RentalException()
    {
    }

    public RentalException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
