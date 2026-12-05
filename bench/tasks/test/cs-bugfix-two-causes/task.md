# The club shop shows wrong stock

The online shop of the club uses `Stock` (`src/Shop/Stock.cs`) to reserve items while they are in a shopping cart.
Two complaints came in:

- Jerseys in abandoned carts stay unavailable long after the 15 minutes; the test `An_abandoned_cart_frees_the_stock`
  in `tests/` fails.
- We sold a jersey that was reserved by another customer: an old cart was checked out after its reservation had
  expired.

The rules in the comment of `Stock` are correct. Fix `Stock` so that it follows them; keep the public interface. The
tests in `tests/` must pass.
