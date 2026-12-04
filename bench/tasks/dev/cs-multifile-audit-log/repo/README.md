# Velo Bern rental

The core of the bike rental: customers rent bikes at stations and return them at any station with a free dock.

- `Model/`: bikes, customers, stations, rentals
- `Repositories/`: storage interfaces and in-memory implementations
- `Pricing/`: tariff and price calculation
- `Validation/`: the business rules (blocked customers, at most two bikes, full stations, cancel window)
- `Services/`: `RentalService` (rent, return, cancel), `StationService` (staff work), `ReportService`, receipts
- `Notifications/`: e-mails to customers
- `Seed/`: the fleet as of December 2026

Times come from a `TimeProvider`, so tests control the clock. Tests run with `dotnet test`.
