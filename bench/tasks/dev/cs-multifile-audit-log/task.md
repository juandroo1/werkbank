# Audit log for rentals and bike moves

For disputes with customers, support needs to see who did what and when. Please add an audit log to `src/Rental`.

New, in namespace `Rental.Auditing`:

- `public sealed record AuditEntry(DateTimeOffset At, string Actor, string Action, string EntityId, string Details)`
- `public interface IAuditLog` with `void Append(AuditEntry entry)` and `IReadOnlyList<AuditEntry> Entries { get; }`
- `public sealed class InMemoryAuditLog : IAuditLog`, which keeps the entries in the order they were appended.

New constructors, with the audit log as the last parameter:

- `RentalService(IBikeRepository, ICustomerRepository, IStationRepository, IRentalRepository, PriceCalculator,
  INotifier, TimeProvider, IAuditLog)`
- `StationService(IBikeRepository, IStationRepository, IRentalRepository, TimeProvider, IAuditLog)`

The existing constructors stay and write to an audit log of their own (`StationService` then uses
`TimeProvider.System`).

Entries, with `At` being the time of the operation from the `TimeProvider`:

| Operation | Actor | Action | EntityId | Details |
|---|---|---|---|---|
| `RentalService.Rent` | customer id | `rental.started` | rental id | `bike=B-0001 station=S-001` |
| `RentalService.Return` | customer id | `rental.ended` | rental id | `bike=B-0001 station=S-010 price=3.50` |
| `RentalService.Cancel` | customer id | `rental.cancelled` | rental id | `bike=B-0001` |
| `StationService.MoveBike` | staff id | `bike.moved` | bike id | `from=S-001 to=S-020` |

In `rental.ended`, `station` is the station of the return and `price` has two decimals with a point. An operation
that fails with an exception writes no entry, and neither does moving a bike to the station where it already is.

The existing tests in `tests/` must keep passing. Tests run with `dotnet test`.
