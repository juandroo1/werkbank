# Pagination for the product list

The shop page shows all products at once; with several thousand products that is too slow. Add pagination to the
library `src/Catalog`, in namespace `Catalog`:

- `public sealed record Page<T>` with the properties `IReadOnlyList<T> Items`, `int PageNumber`, `int PageSize`,
  `int TotalItems`, `int TotalPages`, `bool HasPrevious` and `bool HasNext`.
- An extension method `public static Page<T> Paginate<T>(this IEnumerable<T> source, int pageNumber, int pageSize)`
  in a public static class `Paging`.

Rules:

- Page numbers start at 1. A `pageNumber` below 1 throws an `ArgumentOutOfRangeException`.
- `pageSize` must be between 1 and 100, otherwise `ArgumentOutOfRangeException`.
- `null` as source throws an `ArgumentNullException`.
- `TotalPages` is 0 for an empty source. A page after the last one has no items, but `TotalItems` and `TotalPages`
  are still correct.
- `HasPrevious` is true from page 2 on; `HasNext` is true if there is a page after this one.
- The source is enumerated only once, as it may be a database query.

Tests run with `dotnet test`.
