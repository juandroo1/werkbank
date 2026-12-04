# Split the discounts of OrderService into rules

Marketing wants to add and switch off discounts without touching `OrderService`. Please refactor the discount logic
in `src/Shop` into rules. The behaviour must not change: the existing tests in `tests/Shop.Tests` must keep passing
unchanged.

Target design, all public and in namespace `Shop`:

- `interface IDiscountRule { decimal Discount(Order order, decimal amount); }` returns the discount in CHF on
  `amount`, which is the amount left after the rules before it. A rule that does not apply returns 0. Rules do not
  round.
- `sealed class BulkDiscount : IDiscountRule`: 5 % off every line with at least 10 pieces.
- `sealed class VolumeDiscount : IDiscountRule`: 10 % off when the amount is CHF 200 or more.
- `sealed class LoyaltyDiscount : IDiscountRule`: 3 % for Gold customers.
- Each rule has a public parameterless constructor.
- `OrderService` gets a constructor `OrderService(IEnumerable<IDiscountRule> rules)` that applies the rules in the
  given order, and keeps its parameterless constructor, which uses bulk, volume and loyalty in this order.
- `CalculateTotal` rounds the final amount to 2 decimal places as today (`MidpointRounding.AwayFromZero`).

Tests run with `dotnet test`.
