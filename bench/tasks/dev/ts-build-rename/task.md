# Build fails after renaming `Stop.lineNo`

In the last change, the field `lineNo` of the interface `Stop` (`src/stop.ts`) was renamed to `line`, as the
timetable API now calls it. Since then `tsc -p .` fails, and with it the tests.

Finish the rename so that the project builds and all tests pass again. Keep the name `line`; do not bring `lineNo`
back. Tests run with `tsc -p . && node --test`.
