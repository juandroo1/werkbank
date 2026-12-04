using Rental.Model;

namespace Rental.Repositories;

public sealed class InMemoryRentalRepository : IRentalRepository
{
    private readonly List<RentalRecord> _rentals = [];
    private int _next;

    public RentalRecord? Find(string id) => _rentals.Find(rental => rental.Id == id);

    public IReadOnlyList<RentalRecord> ActiveOf(string customerId) =>
        [.. _rentals.Where(rental => rental.CustomerId == customerId && rental.State == RentalState.Active)];

    public IReadOnlyList<RentalRecord> All() => _rentals.AsReadOnly();

    public void Add(RentalRecord rental)
    {
        ArgumentNullException.ThrowIfNull(rental);
        _rentals.Add(rental);
    }

    public string NextId() => $"R-{++_next:000000}";
}
