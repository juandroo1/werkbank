using Rental.Model;

namespace Rental.Repositories;

public sealed class InMemoryCustomerRepository : ICustomerRepository
{
    private readonly Dictionary<string, Customer> _items = new(StringComparer.Ordinal);

    public Customer? Find(string id) => _items.GetValueOrDefault(id);

    public IReadOnlyList<Customer> All() => [.. _items.Values.OrderBy(item => item.Id, StringComparer.Ordinal)];

    public void Add(Customer customer)
    {
        ArgumentNullException.ThrowIfNull(customer);
        if (!_items.TryAdd(customer.Id, customer))
        {
            throw new ArgumentException($"duplicate customer {customer.Id}", nameof(customer));
        }
    }
}
