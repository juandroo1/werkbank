# Fare quotes

Quotes for single tickets in the Bern network. `data/network.json` holds the stops with their tariff zone and the
links between neighbouring stops (both directions). `quote(network, "Zytglogge", "Worb Dorf")` finds the stops by
name and the route with the fewest links.

- `src/network.ts`: loading and checking the network file
- `src/graph.ts`: neighbours and breadth-first search
- `src/names.ts`: finding stops by name
- `src/fares.ts`: prices by number of zones
- `src/quote.ts`: the quote

Tests run with `tsc -p . && node --test`.
