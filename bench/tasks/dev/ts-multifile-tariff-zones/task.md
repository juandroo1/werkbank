# Fare quotes need the number of zones and the price

The fare quote (`quote` in `src/quote.ts`) only tells how many links a trip has. The ticket machine needs the
number of tariff zones and the price. Please extend `Quote` with two fields:

- `zones: number`: the number of different zones of the stops on the route, start and destination included.
- `price: number`: the price of a single ticket for that many zones, from `priceForZones` in `src/fares.ts`.

The route is the one with the fewest links. If there are several, take the one with the fewest zone changes (a
change is a link between two stops in different zones). The network in `data/network.json` is large; the quote must
stay fast (well below a second per quote).

A trip from a stop to itself has 0 links and 1 zone. The other fields and the errors of `quote` stay as they are.
The existing tests in `tests/` must keep passing. Tests run with `tsc -p . && node --test`.
