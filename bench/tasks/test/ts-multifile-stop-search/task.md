# Better stop search

Users complain that the search field only finds a stop if they type the beginning of its name exactly:
`bumpliz` does not find `Bümpliz`, `bahnhof bern` does not find `Bern, Bahnhof`, and one typo finds nothing at all.
Please improve `searchStops` (`src/api.ts`); the code is spread over the files in `src/`. The rules:

1. **Normalization** of names and queries: case does not matter; letters with accents or umlauts match the plain
   letter (`ü` matches `u`, `é` matches `e`); the characters `, . - / ( )` count as spaces; several spaces count as
   one.
2. **Words**: the normalized query and name are split into words at spaces. A stop matches if every query word is
   the beginning (prefix) of a word of the name, in any order. Two query words may match the same name word.
3. **One typo**: a query word with at least 4 letters that is not a prefix of any name word also matches a whole name
   word that differs from it by one letter inserted, removed or replaced, or by two neighbouring letters swapped.
4. **Order**: first the stops whose normalized name equals the normalized query, then the stops where every query word
   matched by rule 2, then those that needed rule 3. Within each group: more lines first, then by normalized name
   (code point order), then by id.
5. At most `limit` results (default 10). A query that is empty after normalization returns no stops.

Only the name is searched, not the municipality. Keep the signatures of `buildIndex` and `searchStops`. The existing
tests in `tests/` must keep passing. Tests run with `tsc -p . && node --test`.
