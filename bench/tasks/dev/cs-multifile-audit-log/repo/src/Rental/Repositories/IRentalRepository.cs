using Rental.Model;

namespace Rental.Repositories;

public interface IRentalRepository
{
    RentalRecord? Find(string id);

    IReadOnlyList<RentalRecord> ActiveOf(string customerId);

    IReadOnlyList<RentalRecord> All();

    void Add(RentalRecord rental);

    /// <summary>A new, unique rental id like R-000042.</summary>
    string NextId();
}
