using Rental.Model;
using Rental.Repositories;
using Rental.Services;

namespace Rental.Validation;

/// <summary>The business rules of renting and returning, separate from the service so they can be tested alone.</summary>
public sealed class RentalRules
{
    public const int MaxActiveRentals = 2;

    public static readonly TimeSpan CancelWindow = TimeSpan.FromMinutes(2);

    private readonly IRentalRepository _rentals;
    private readonly IBikeRepository _bikes;

    public RentalRules(IRentalRepository rentals, IBikeRepository bikes)
    {
        _rentals = rentals;
        _bikes = bikes;
    }

    public void CheckCanRent(Customer customer, Bike bike)
    {
        if (customer.Blocked)
        {
            throw new RentalException($"customer {customer.Id} is blocked");
        }

        if (bike.Status != BikeStatus.Available)
        {
            throw new RentalException($"bike {bike.Id} is not available");
        }

        if (_rentals.ActiveOf(customer.Id).Count >= MaxActiveRentals)
        {
            throw new RentalException($"customer {customer.Id} already has {MaxActiveRentals} bikes");
        }
    }

    public void CheckCanReturn(RentalRecord rental, Station station)
    {
        if (rental.State != RentalState.Active)
        {
            throw new RentalException($"rental {rental.Id} is not active");
        }

        CheckHasRoom(station);
    }

    public void CheckHasRoom(Station station)
    {
        var parked = _bikes.All().Count(bike => bike.StationId == station.Id);
        if (parked >= station.Capacity)
        {
            throw new RentalException($"station {station.Id} is full");
        }
    }

    public void CheckCanCancel(RentalRecord rental, DateTimeOffset now)
    {
        if (rental.State != RentalState.Active)
        {
            throw new RentalException($"rental {rental.Id} is not active");
        }

        if (now - rental.Start > CancelWindow)
        {
            throw new RentalException($"rental {rental.Id} can no longer be cancelled");
        }
    }
}
