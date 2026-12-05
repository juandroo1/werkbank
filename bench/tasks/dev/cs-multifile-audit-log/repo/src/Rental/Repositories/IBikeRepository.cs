using Rental.Model;

namespace Rental.Repositories;

public interface IBikeRepository
{
    Bike? Find(string id);

    IReadOnlyList<Bike> All();

    void Add(Bike bike);
}
