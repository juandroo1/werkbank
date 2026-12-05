# The departure cache keeps the wrong entries

The departure board caches the departures of recently requested stops in `TtlCache` (`src/cache.ts`). Since we
switched it on, the kiosk shows odd things:

- A stop whose departures were just refreshed sometimes has to be loaded again right away.
- Now and then departures are shown although their lifetime is over.
- The monitoring page shows more cached stops than there should be, and the stops that the kiosk checks with `has`
  stay in the cache longer than others.

The intended behaviour is described in the comments of `src/cache.ts`; it is correct. Fix `TtlCache` so that it behaves
as described, without changing its public interface. Tests run with `tsc -p . && node --test`; the tests in `tests/`
must pass.
