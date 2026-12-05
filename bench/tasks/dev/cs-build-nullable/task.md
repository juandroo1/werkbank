# The build fails since warnings are errors

We switched on `TreatWarningsAsErrors` in `Directory.Build.props`, together with the nullable reference types that
were already on. Since then `dotnet build` fails with nullable warnings in `src/Library`.

Fix the code so that it builds without warnings. Do not hide the warnings: no `#nullable disable`, no
`#pragma warning disable`, no null-forgiving operator (`!`), and no `NoWarn`, `WarningsNotAsErrors`, `Nullable` or
`TreatWarningsAsErrors` in the project files. `Directory.Build.props` stays as it is.

Behaviour, as the team intended it:

- `Book` and `Author` are created with object initializers. `Isbn`, `Title` and `Author` of a book and `Name` of an
  author must be set; `Subtitle` is optional.
- `Library.FindByIsbn` returns `null` if there is no such book.
- `Library.BorrowerOf` returns `null` if the book is not lent.
- `Library.DisplayTitle` is `"Title: Subtitle"`, or only the title if there is no subtitle or it is empty.
- `Library.Lend` throws a `KeyNotFoundException` for an unknown ISBN and an `InvalidOperationException` if the book
  is already lent. `Return` of a book that is not lent does nothing.
- `Overdue` may have no subscribers; `CheckOverdue` must not fail then.

Tests run with `dotnet test`.
