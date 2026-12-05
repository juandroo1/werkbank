# Wrong fees for members who join at the end of a month

New members pay a pro-rata fee for their first year (`firstYearFee` in `src/billing.ts`). Members who join at the end
of a month get wrong fees, some even negative ones; the test "joining at the end of March" in `tests/` fails. Our
developer left a FIXME in `billing.ts`: he thinks it is a time zone problem, because the server runs in UTC and the
club is in Europe/Zurich.

The occupancy report (`src/occupancy.ts`) also looks odd for some months.

Find the actual cause and fix it. The rules in the comments of `billing.ts`, `occupancy.ts` and `calendar.ts` are
correct. Keep the exported functions and their behaviour as documented. Tests run with `tsc -p . && node --test`; the
tests in `tests/` must keep passing.
