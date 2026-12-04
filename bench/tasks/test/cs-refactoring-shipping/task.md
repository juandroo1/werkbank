# Split the shipping cost switch into rules

`ShippingCost.Calculate` in `src/Shipping` is one large `switch` over the shipping method. A new method is planned,
and the logistics team wants to change the rules of one method without touching the others. Please refactor. The
results must not change: the existing tests in `tests/Shipping.Tests` must keep passing unchanged.

Target design, all public and in namespace `Shipping`:

- `interface IShippingRule { ShippingMethod Method { get; } decimal Cost(Parcel parcel); }`: the cost in CHF of a
  parcel with this method, with the same rounding and the same exceptions as today.
- One sealed class per method with a public parameterless constructor: `EconomyRule`, `PriorityRule`,
  `ExpressRule`, `BulkyRule` and `PickupRule`.
- `ShippingCost` gets a constructor `ShippingCost(IEnumerable<IShippingRule> rules)`. Two rules for the same method
  throw an `ArgumentException`. `Calculate` of a method without a rule throws a `NotSupportedException`.
- The parameterless constructor of `ShippingCost` stays and uses the five rules above.
- `Calculate` contains no `switch` over the method any more.

Tests run with `dotnet test`.
