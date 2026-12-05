using Rental.Model;

namespace Rental.Repositories;

public sealed class InMemoryStationRepository : IStationRepository
{
    private readonly Dictionary<string, Station> _items = new(StringComparer.Ordinal);

    public Station? Find(string id) => _items.GetValueOrDefault(id);

    public IReadOnlyList<Station> All() => [.. _items.Values.OrderBy(item => item.Id, StringComparer.Ordinal)];

    public void Add(Station station)
    {
        ArgumentNullException.ThrowIfNull(station);
        if (!_items.TryAdd(station.Id, station))
        {
            throw new ArgumentException($"duplicate station {station.Id}", nameof(station));
        }
    }
}
