# Some stops appear twice in the stop list

Users see `Zytglogge` twice in the stop list of the app.

The feed sometimes delivers the same stop twice, with the same `id` but a slightly different name (for example with
a trailing space). A stop is identified by its `id`: each id must appear exactly once in `stopList(raw)`
(`src/stops.ts`), with the name of its first entry in the feed. Different stops may have the same name (there is a
`Bahnhof` in many towns); they must all stay in the list. The list stays sorted by name.

Tests run with `tsc -p . && node --test`.
