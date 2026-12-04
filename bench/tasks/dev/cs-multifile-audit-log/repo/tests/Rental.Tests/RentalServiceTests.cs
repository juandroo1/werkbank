using Rental.Model;
using Rental.Notifications;
using Rental.Pricing;
using Rental.Seed;
using Rental.Services;
using Xunit;

namespace Rental.Tests;

public class RentalServiceTests
{
    private static readonly DateTimeOffset Morning = new(2026, 12, 4, 7, 30, 0, TimeSpan.Zero);

    private readonly Fleet _fleet = Fleet.FromSeed();
    private readonly ManualTime _time = new(Morning);
    private readonly OutboxNotifier _outbox = new();
    private readonly RentalService _service;

    public RentalServiceTests()
    {
        _service = new RentalService(
            _fleet.Bikes, _fleet.Customers, _fleet.Stations, _fleet.Rentals, new PriceCalculator(), _outbox, _time);
    }

    [Fact]
    public void The_seed_has_a_fleet()
    {
        Assert.True(_fleet.Stations.All().Count > 100);
        Assert.True(_fleet.Bikes.All().Count > 1000);
        Assert.All(_fleet.Bikes.All(), bike => Assert.NotNull(_fleet.Stations.Find(bike.StationId!)));
    }

    [Fact]
    public void Rent_and_return()
    {
        var rental = _service.Rent("C-0001", "B-0001");
        Assert.Equal("R-000001", rental.Id);
        Assert.Equal("S-001", rental.FromStationId);
        Assert.Equal(BikeStatus.Rented, _fleet.Bikes.Find("B-0001")!.Status);

        _time.Advance(TimeSpan.FromMinutes(42));
        _service.Return(rental.Id, "S-010");
        Assert.Equal(RentalState.Ended, rental.State);
        Assert.Equal("S-010", _fleet.Bikes.Find("B-0001")!.StationId);
        Assert.Single(_outbox.Sent);
        Assert.Contains("Price CHF", _outbox.Sent[0].Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Prices()
    {
        var prices = new PriceCalculator();
        Assert.Equal(1.00m, prices.Price(TimeSpan.Zero, false, Tier.Standard));
        Assert.Equal(3.50m, prices.Price(TimeSpan.FromMinutes(30), false, Tier.Standard));
        Assert.Equal(8.00m, prices.Price(TimeSpan.FromMinutes(31), true, Tier.Standard));
        Assert.Equal(1.00m, prices.Price(TimeSpan.FromMinutes(30), true, Tier.Plus));
        Assert.Equal(30.00m, prices.Price(TimeSpan.FromHours(20), false, Tier.Standard));
    }

    [Fact]
    public void At_most_two_bikes()
    {
        _service.Rent("C-0002", "B-0001");
        _service.Rent("C-0002", "B-0002");
        var error = Assert.Throws<RentalException>(() => _service.Rent("C-0002", "B-0003"));
        Assert.Equal("customer C-0002 already has 2 bikes", error.Message);
    }

    [Fact]
    public void Cancel_within_two_minutes()
    {
        var rental = _service.Rent("C-0003", "B-0004");
        _time.Advance(TimeSpan.FromSeconds(90));
        _service.Cancel(rental.Id);
        Assert.Equal(RentalState.Cancelled, rental.State);
        Assert.Equal(0m, rental.Price);

        var late = _service.Rent("C-0003", "B-0004");
        _time.Advance(TimeSpan.FromMinutes(3));
        Assert.Throws<RentalException>(() => _service.Cancel(late.Id));
    }

    [Fact]
    public void Staff_moves_bikes()
    {
        var stations = new StationService(_fleet.Bikes, _fleet.Stations, _fleet.Rentals);
        var bike = _fleet.Bikes.Find("B-0005")!;
        stations.MoveBike("staff-7", bike.Id, "S-020");
        Assert.Equal("S-020", bike.StationId);
        Assert.Contains(bike, stations.BikesAt("S-020"));
    }
}
