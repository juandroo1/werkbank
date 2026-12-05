using Rental.Model;

namespace Rental.Repositories;

public sealed class InMemoryBikeRepository : IBikeRepository
{
    private readonly Dictionary<string, Bike> _items = new(StringComparer.Ordinal);

    public Bike? Find(string id) => _items.GetValueOrDefault(id);

    public IReadOnlyList<Bike> All() => [.. _items.Values.OrderBy(item => item.Id, StringComparer.Ordinal)];

    public void Add(Bike bike)
    {
        ArgumentNullException.ThrowIfNull(bike);
        if (!_items.TryAdd(bike.Id, bike))
        {
            throw new ArgumentException($"duplicate bike {bike.Id}", nameof(bike));
        }
    }
}
