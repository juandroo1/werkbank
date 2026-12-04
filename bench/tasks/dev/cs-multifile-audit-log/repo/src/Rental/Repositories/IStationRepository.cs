using Rental.Model;

namespace Rental.Repositories;

public interface IStationRepository
{
    Station? Find(string id);

    IReadOnlyList<Station> All();

    void Add(Station station);
}
