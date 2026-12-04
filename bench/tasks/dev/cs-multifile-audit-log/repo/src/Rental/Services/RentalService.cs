using System.Globalization;

using Rental.Model;
using Rental.Notifications;
using Rental.Pricing;
using Rental.Repositories;
using Rental.Validation;

namespace Rental.Services;

/// <summary>Renting, returning and cancelling bikes.</summary>
public sealed class RentalService
{
    private readonly IBikeRepository _bikes;
    private readonly ICustomerRepository _customers;
    private readonly IStationRepository _stations;
    private readonly IRentalRepository _rentals;
    private readonly PriceCalculator _prices;
    private readonly RentalRules _rules;
    private readonly INotifier _notifier;
    private readonly TimeProvider _time;

    public RentalService(
        IBikeRepository bikes,
        ICustomerRepository customers,
        IStationRepository stations,
        IRentalRepository rentals,
        PriceCalculator prices,
        INotifier notifier,
        TimeProvider time)
    {
        _bikes = bikes;
        _customers = customers;
        _stations = stations;
        _rentals = rentals;
        _prices = prices;
        _notifier = notifier;
        _time = time;
        _rules = new RentalRules(rentals, bikes);
    }

    /// <summary>The customer takes the bike from its station.</summary>
    public RentalRecord Rent(string customerId, string bikeId)
    {
        var customer = _customers.Find(customerId) ?? throw new RentalException($"unknown customer {customerId}");
        var bike = _bikes.Find(bikeId) ?? throw new RentalException($"unknown bike {bikeId}");
        _rules.CheckCanRent(customer, bike);

        var station = bike.StationId ?? throw new RentalException($"bike {bike.Id} is not at a station");
        var rental = new RentalRecord(_rentals.NextId(), bike.Id, customer.Id, station, _time.GetUtcNow());
        _rentals.Add(rental);
        bike.Status = BikeStatus.Rented;
        bike.StationId = null;
        bike.Rentals++;
        return rental;
    }

    /// <summary>The customer returns the bike at a station; the price is charged and a receipt sent.</summary>
    public RentalRecord Return(string rentalId, string stationId)
    {
        var rental = _rentals.Find(rentalId) ?? throw new RentalException($"unknown rental {rentalId}");
        var station = _stations.Find(stationId) ?? throw new RentalException($"unknown station {stationId}");
        _rules.CheckCanReturn(rental, station);

        var bike = _bikes.Find(rental.BikeId) ?? throw new InvalidOperationException($"bike {rental.BikeId} is gone");
        var customer = _customers.Find(rental.CustomerId)
            ?? throw new InvalidOperationException($"customer {rental.CustomerId} is gone");
        var end = _time.GetUtcNow();
        rental.End = end;
        rental.ToStationId = station.Id;
        rental.Price = _prices.Price(end - rental.Start, bike.Electric, customer.Tier);
        rental.State = RentalState.Ended;
        bike.Status = BikeStatus.Available;
        bike.StationId = station.Id;

        _notifier.Send(customer.Email, "Your ride with Velo Bern", Receipt.Text(rental, bike, station));
        return rental;
    }

    /// <summary>Cancels a rental within two minutes of its start, e.g. because the bike is broken. Free of charge.</summary>
    public RentalRecord Cancel(string rentalId)
    {
        var rental = _rentals.Find(rentalId) ?? throw new RentalException($"unknown rental {rentalId}");
        var now = _time.GetUtcNow();
        _rules.CheckCanCancel(rental, now);

        var bike = _bikes.Find(rental.BikeId) ?? throw new InvalidOperationException($"bike {rental.BikeId} is gone");
        rental.End = now;
        rental.Price = 0m;
        rental.State = RentalState.Cancelled;
        bike.Status = BikeStatus.Available;
        bike.StationId = rental.FromStationId;
        bike.Rentals--;
        return rental;
    }

    public static string FormatPrice(decimal price) => price.ToString("0.00", CultureInfo.InvariantCulture);
}
