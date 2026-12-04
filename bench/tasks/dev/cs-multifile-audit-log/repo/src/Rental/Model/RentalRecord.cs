namespace Rental.Model;

public enum RentalState
{
    Active,
    Ended,
    Cancelled,
}

/// <summary>One rental of a bike by a customer.</summary>
public sealed class RentalRecord
{
    public RentalRecord(string id, string bikeId, string customerId, string fromStationId, DateTimeOffset start)
    {
        Id = id;
        BikeId = bikeId;
        CustomerId = customerId;
        FromStationId = fromStationId;
        Start = start;
    }

    public string Id { get; }

    public string BikeId { get; }

    public string CustomerId { get; }

    public string FromStationId { get; }

    public string? ToStationId { get; set; }

    public DateTimeOffset Start { get; }

    public DateTimeOffset? End { get; set; }

    public decimal? Price { get; set; }

    public RentalState State { get; set; } = RentalState.Active;

    public TimeSpan? Duration => End - Start;
}
