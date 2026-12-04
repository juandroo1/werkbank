using Rental.Model;

namespace Rental.Repositories;

public interface ICustomerRepository
{
    Customer? Find(string id);

    IReadOnlyList<Customer> All();

    void Add(Customer customer);
}
