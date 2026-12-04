using Rental.Model;
using Rental.Repositories;

namespace Rental.Services;

/// <summary>Monthly figures for the operator.</summary>
public sealed class ReportService
{
    private readonly IRentalRepository _rentals;

    public ReportService(IRentalRepository rentals)
    {
        _rentals = rentals;
    }

    public decimal Revenue(DateTimeOffset from, DateTimeOffset to) =>
        _rentals.All()
            .Where(rental => rental.State == RentalState.Ended && rental.End >= from && rental.End < to)
            .Sum(rental => rental.Price ?? 0m);

    public IReadOnlyList<(string StationId, int Starts)> BusiestStations(int count) =>
    [
        .. _rentals.All()
            .Where(rental => rental.State != RentalState.Cancelled)
            .GroupBy(rental => rental.FromStationId)
            .Select(group => (StationId: group.Key, Starts: group.Count()))
            .OrderByDescending(entry => entry.Starts)
            .ThenBy(entry => entry.StationId, StringComparer.Ordinal)
            .Take(count),
    ];

    public TimeSpan AverageDuration()
    {
        var ended = _rentals.All().Where(rental => rental.State == RentalState.Ended).ToList();
        return ended.Count == 0
            ? TimeSpan.Zero
            : TimeSpan.FromTicks((long)ended.Average(rental => rental.Duration!.Value.Ticks));
    }
}
