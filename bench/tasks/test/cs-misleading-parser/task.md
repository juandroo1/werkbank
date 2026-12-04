# Network report shows a stop "Bern" with far too many lines

The planning team reads the network report (`NetworkReport.Render` over `data/lines`) every week. Since the latest
timetable export it lists a stop `Bern` with 79 lines at the top, followed by `Thun` and `Köniz`. There is no stop
called just `Bern`, and stops such as `Bern (Kirchenfeld)` or `Bern (Weissenbühl)` are missing from the network.

A colleague thinks the parser loses the part of a stop name in parentheses; see the TODO in
`src/Lines/Syntax/Parser.cs`.

How stop names are compared is described in `docs/FORMAT.md`. Fix the bug in `src/Lines` and keep the public
interface. The line files in `data/` are the real export and must not be changed. The existing tests in `tests/`
must keep passing. Tests run with `dotnet test`.
