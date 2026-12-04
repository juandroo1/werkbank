namespace Rental.Model;

/// <summary>A station with docks for bikes.</summary>
public sealed record Station(string Id, string Name, int Capacity, double Latitude, double Longitude);
