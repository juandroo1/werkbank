namespace Shop;

public sealed class ReservationNotFoundException(Guid id) : Exception($"Reservation {id} does not exist or is no longer active");

public sealed class OutOfStockException(string sku, int requested, int available)
    : Exception($"Only {available} of {sku} available, {requested} requested");

/// <summary>
/// Stock of the club shop (jerseys, balls, grips). Items in a shopping cart are reserved for 15 minutes.
/// <list type="bullet">
/// <item>A reservation made at time t is active while now &lt; t + 15 minutes, unless it was cancelled or completely
/// confirmed. Expired reservations never count.</item>
/// <item><see cref="Available"/> is the stock on hand minus the quantities that active reservations still hold.</item>
/// <item><see cref="Reserve"/> needs that much available, otherwise <see cref="OutOfStockException"/>.</item>
/// <item><see cref="Confirm"/> sells part or all of what an active reservation holds: the stock on hand goes down by that
/// quantity and the reservation holds that much less. Confirming more than it holds, or a reservation that is not active,
/// throws (<see cref="ArgumentOutOfRangeException"/> or <see cref="ReservationNotFoundException"/>).</item>
/// <item><see cref="Cancel"/> ends an active reservation; what it still holds becomes available again. Cancelling a
/// reservation that is not active throws <see cref="ReservationNotFoundException"/>.</item>
/// </list>
/// </summary>
public sealed class Stock
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    private sealed class Reservation(string sku, int quantity, DateTimeOffset created)
    {
        public string Sku { get; } = sku;

        public int Quantity { get; } = quantity;

        public int Confirmed { get; set; }

        public DateTimeOffset Created { get; } = created;
    }

    private readonly Dictionary<string, int> _onHand = [];
    private readonly Dictionary<Guid, Reservation> _reservations = [];

    public void Receive(string sku, int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        _onHand[sku] = OnHand(sku) + quantity;
    }

    public int OnHand(string sku) => _onHand.GetValueOrDefault(sku);

    public int Available(string sku, DateTimeOffset now) =>
        OnHand(sku) - _reservations.Values.Where(reservation => reservation.Sku == sku).Sum(reservation => reservation.Quantity - reservation.Confirmed);

    public Guid Reserve(string sku, int quantity, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        RemoveExpired(now);
        var available = Available(sku, now);
        if (quantity > available)
        {
            throw new OutOfStockException(sku, quantity, available);
        }

        var id = Guid.NewGuid();
        _reservations[id] = new Reservation(sku, quantity, now);
        return id;
    }

    public void Confirm(Guid id, int quantity, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        if (!_reservations.TryGetValue(id, out var reservation))
        {
            throw new ReservationNotFoundException(id);
        }

        if (quantity > reservation.Quantity - reservation.Confirmed)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), "More than the reservation holds");
        }

        reservation.Confirmed += quantity;
        _onHand[reservation.Sku] = OnHand(reservation.Sku) - quantity;
        if (reservation.Confirmed == reservation.Quantity)
        {
            _reservations.Remove(id);
        }
    }

    public void Cancel(Guid id, DateTimeOffset now)
    {
        if (!_reservations.Remove(id))
        {
            throw new ReservationNotFoundException(id);
        }
    }

    private void RemoveExpired(DateTimeOffset now)
    {
        foreach (var (id, reservation) in _reservations.ToList())
        {
            if (now > reservation.Created + Lifetime)
            {
                _reservations.Remove(id);
            }
        }
    }
}
