using Rental.Auditing;
using Rental.Notifications;
using Rental.Pricing;
using Rental.Seed;
using Rental.Services;
using Xunit;

namespace Rental.Tests;

public class AuditLogTests
{
    private static readonly DateTimeOffset Morning = new(2026, 12, 4, 7, 30, 0, TimeSpan.Zero);

    private readonly Fleet _fleet = Fleet.FromSeed();
    private readonly ManualTime _time = new(Morning);
    private readonly InMemoryAuditLog _audit = new();
    private readonly RentalService _rentals;
    private readonly StationService _stations;

    public AuditLogTests()
    {
        _rentals = new RentalService(
            _fleet.Bikes, _fleet.Customers, _fleet.Stations, _fleet.Rentals, new PriceCalculator(), NullNotifier.Instance, _time, _audit);
        _stations = new StationService(_fleet.Bikes, _fleet.Stations, _fleet.Rentals, _time, _audit);
    }

    [Fact]
    public void Rent_and_return_are_logged()
    {
        var rental = _rentals.Rent("C-0001", "B-0001");
        _time.Advance(TimeSpan.FromMinutes(25));
        _rentals.Return(rental.Id, "S-010");

        Assert.Equal(
            [
                new AuditEntry(Morning, "C-0001", "rental.started", "R-000001", "bike=B-0001 station=S-001"),
                new AuditEntry(Morning.AddMinutes(25), "C-0001", "rental.ended", "R-000001", $"bike=B-0001 station=S-010 price={RentalService.FormatPrice(rental.Price ?? -1m)}"),
            ],
            _audit.Entries);
        Assert.EndsWith("price=3.50", _audit.Entries[1].Details, StringComparison.Ordinal);
    }

    [Fact]
    public void Prices_have_two_decimals_with_a_point()
    {
        var culture = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-CH");
            var rental = _rentals.Rent("C-0002", "B-0002");
            _time.Advance(TimeSpan.FromMinutes(95));
            _rentals.Return(rental.Id, "S-020");
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = culture;
        }

        var ended = Assert.Single(_audit.Entries, entry => entry.Action == "rental.ended");
        Assert.Matches(@"^bike=B-0002 station=S-020 price=\d+\.\d\d$", ended.Details);
    }

    [Fact]
    public void Cancel_is_logged()
    {
        var rental = _rentals.Rent("C-0003", "B-0004");
        _time.Advance(TimeSpan.FromSeconds(70));
        _rentals.Cancel(rental.Id);

        Assert.Equal(
            new AuditEntry(Morning.AddSeconds(70), "C-0003", "rental.cancelled", rental.Id, "bike=B-0004"),
            _audit.Entries[^1]);
        Assert.Equal(2, _audit.Entries.Count);
    }

    [Fact]
    public void Moving_a_bike_is_logged()
    {
        _time.Advance(TimeSpan.FromHours(2));
        _stations.MoveBike("staff-7", "B-0005", "S-020");

        Assert.Equal([new AuditEntry(Morning.AddHours(2), "staff-7", "bike.moved", "B-0005", "from=S-002 to=S-020")], _audit.Entries);
    }

    [Fact]
    public void Moving_a_bike_to_its_own_station_writes_nothing()
    {
        _stations.MoveBike("staff-7", "B-0005", "S-002");
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public void Failed_operations_write_nothing()
    {
        Assert.Throws<RentalException>(() => _rentals.Rent("C-9999", "B-0001"));
        Assert.Throws<RentalException>(() => _rentals.Rent("C-0001", "B-9999"));
        _rentals.Rent("C-0004", "B-0006");
        _rentals.Rent("C-0004", "B-0007");
        Assert.Throws<RentalException>(() => _rentals.Rent("C-0004", "B-0008"));
        Assert.Throws<RentalException>(() => _rentals.Return("R-999999", "S-001"));
        var late = _rentals.Rent("C-0005", "B-0009");
        _time.Advance(TimeSpan.FromMinutes(5));
        Assert.Throws<RentalException>(() => _rentals.Cancel(late.Id));
        Assert.Throws<RentalException>(() => _stations.MoveBike("staff-1", "B-0006", "S-020"));
        Assert.Throws<RentalException>(() => _stations.MoveBike("staff-1", "B-0010", "S-999"));

        Assert.Equal(["rental.started", "rental.started", "rental.started"], _audit.Entries.Select(entry => entry.Action));
    }

    [Fact]
    public void The_in_memory_log_keeps_the_order()
    {
        IAuditLog log = new InMemoryAuditLog();
        Assert.Empty(log.Entries);
        var first = new AuditEntry(Morning, "a", "x", "1", "");
        var second = new AuditEntry(Morning.AddDays(-1), "b", "y", "2", "d");
        log.Append(first);
        log.Append(second);
        Assert.Equal([first, second], log.Entries);
    }

    [Fact]
    public void The_old_constructors_still_work()
    {
        var rentals = new RentalService(
            _fleet.Bikes, _fleet.Customers, _fleet.Stations, _fleet.Rentals, new PriceCalculator(), NullNotifier.Instance, _time);
        var stations = new StationService(_fleet.Bikes, _fleet.Stations, _fleet.Rentals);
        rentals.Rent("C-0010", "B-0011");
        stations.MoveBike("staff-2", "B-0012", "S-020");
        Assert.Empty(_audit.Entries);
    }
}
