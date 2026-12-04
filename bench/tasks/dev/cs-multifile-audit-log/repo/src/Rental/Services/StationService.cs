using Rental.Model;
using Rental.Repositories;
using Rental.Validation;

namespace Rental.Services;

/// <summary>Work of the staff at the stations: moving bikes and sending them to repair.</summary>
public sealed class StationService
{
    private readonly IBikeRepository _bikes;
    private readonly IStationRepository _stations;
    private readonly RentalRules _rules;

    public StationService(IBikeRepository bikes, IStationRepository stations, IRentalRepository rentals)
    {
        _bikes = bikes;
        _stations = stations;
        _rules = new RentalRules(rentals, bikes);
    }

    /// <summary>Bikes parked at the station.</summary>
    public IReadOnlyList<Bike> BikesAt(string stationId) =>
        [.. _bikes.All().Where(bike => bike.StationId == stationId)];

    /// <summary>A member of staff moves an available bike to another station, e.g. to balance the fleet.</summary>
    public void MoveBike(string staffId, string bikeId, string toStationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(staffId);
        var bike = _bikes.Find(bikeId) ?? throw new RentalException($"unknown bike {bikeId}");
        var station = _stations.Find(toStationId) ?? throw new RentalException($"unknown station {toStationId}");
        if (bike.Status != BikeStatus.Available)
        {
            throw new RentalException($"bike {bike.Id} is not available");
        }

        if (bike.StationId == station.Id)
        {
            return;
        }

        _rules.CheckHasRoom(station);
        bike.StationId = station.Id;
    }

    /// <summary>Takes a bike out of service.</summary>
    public void SendToRepair(string bikeId)
    {
        var bike = _bikes.Find(bikeId) ?? throw new RentalException($"unknown bike {bikeId}");
        if (bike.Status == BikeStatus.Rented)
        {
            throw new RentalException($"bike {bike.Id} is rented");
        }

        bike.Status = BikeStatus.InRepair;
    }

    /// <summary>Stations with less than <paramref name="share"/> of their docks used, emptiest first.</summary>
    public IReadOnlyList<(Station Station, int Bikes)> NeedingBikes(double share)
    {
        var counts = _bikes.All()
            .Where(bike => bike.StationId is not null && bike.Status == BikeStatus.Available)
            .GroupBy(bike => bike.StationId!)
            .ToDictionary(group => group.Key, group => group.Count());
        return
        [
            .. _stations.All()
                .Select(station => (Station: station, Bikes: counts.GetValueOrDefault(station.Id)))
                .Where(entry => entry.Bikes < entry.Station.Capacity * share)
                .OrderBy(entry => (double)entry.Bikes / entry.Station.Capacity)
                .ThenBy(entry => entry.Station.Id, StringComparer.Ordinal),
        ];
    }
}
