# Changelog

## Unreleased

- Departures have an optional platform. The board shows it as `Gleis <platform>` at the end of the line, and
  `filter_platform` keeps the departures of one platform. (branch `platforms`)
- Renamed `Departure.dep_time` to `Departure.departure`, as in the timetable API. (branch `rename-departure`)

## 1.2.0

- The board pads line and destination so that the times are aligned.
- `next_departures` skips departures that have already left.
