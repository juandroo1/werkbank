# Departure board is empty shortly before midnight

Reported from the stop Zytglogge: at 23:50 the departure board shows no trams, although line 6 leaves at 00:05.
`minutesUntil("00:05", "23:50")` returns -1425; it should return 15.

A departure earlier than now is the one on the next day. A departure at exactly now is 0 minutes away. Fix it so
that `nextDepartures` also shows departures after midnight, soonest first.

Keep the interface: `minutesUntil(departure: string, now: string): number` in `src/time.ts` and
`nextDepartures(timetable, now, count)` in `src/departures.ts`. Tests run with `tsc -p . && node --test`.
