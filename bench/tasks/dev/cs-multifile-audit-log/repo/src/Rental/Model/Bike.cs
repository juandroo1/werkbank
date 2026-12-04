namespace Rental.Model;

public enum BikeStatus
{
    Available,
    Rented,
    InRepair,
}

/// <summary>A bike of the fleet. A bike that is not rented stands at a station.</summary>
public sealed class Bike
{
    public Bike(string id, string model, bool electric, string stationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        Id = id;
        Model = model;
        Electric = electric;
        StationId = stationId;
    }

    public string Id { get; }

    public string Model { get; }

    public bool Electric { get; }

    /// <summary>The station of the bike; null while it is rented.</summary>
    public string? StationId { get; set; }

    public BikeStatus Status { get; set; } = BikeStatus.Available;

    public int Rentals { get; set; }
}
