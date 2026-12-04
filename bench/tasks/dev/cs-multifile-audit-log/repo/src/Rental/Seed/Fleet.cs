using Rental.Model;
using Rental.Repositories;

namespace Rental.Seed;

/// <summary>Repositories filled with the seed data.</summary>
public sealed class Fleet
{
    public InMemoryBikeRepository Bikes { get; } = new();

    public InMemoryCustomerRepository Customers { get; } = new();

    public InMemoryStationRepository Stations { get; } = new();

    public InMemoryRentalRepository Rentals { get; } = new();

    public static Fleet FromSeed()
    {
        var fleet = new Fleet();
        foreach (var station in SeedData.Stations)
        {
            fleet.Stations.Add(station);
        }

        foreach (var (id, model, electric, stationId) in SeedData.Bikes)
        {
            fleet.Bikes.Add(new Bike(id, model, electric, stationId));
        }

        foreach (var customer in SeedData.Customers)
        {
            fleet.Customers.Add(customer with { });
        }

        return fleet;
    }
}
