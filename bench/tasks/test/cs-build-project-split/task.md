# Build fails after splitting the project

To share the data model with the new kiosk app, the last change moved the model classes from `src/Timetable` into
a new project `src/Timetable.Core`, with the namespace `Timetable.Core`. Since then `dotnet build` fails.

Make the solution build and the tests pass again. The model stays in `Timetable.Core`: `Departure`, `Stop`,
`TimeOfDayParser` and `Platform` live in the assembly `Timetable.Core`, namespace `Timetable.Core`, and must not
depend on `Timetable`. The services stay in `src/Timetable`, namespace `Timetable`. Do not move files back and do
not copy classes. The existing tests in `tests/` must pass.
