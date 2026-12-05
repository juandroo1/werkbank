# The court plan is wrong after a rebuild

Court reservations are stored as events (`src/Reservations/EventStore.cs`), and the court plan is the projection
`CourtSchedule` (`src/Reservations/CourtSchedule.cs`). The live plan follows the store through a subscription; at night
a job stores a snapshot of the plan, and after a restart the plan is rebuilt from the latest snapshot plus the newer
events. The rules of the projection are in the comments of `CourtSchedule` and `EventStore`; they are correct.

Since we added snapshots, the office reports:

- After a restart, bookings show up as rejected although the member has the court, and cancelled bookings sometimes
  come back. The test `Rebuild_from_the_nightly_snapshot` in `tests/` fails.
- When two members want the same slot, a rebuilt plan sometimes gives it to the member who asked later.
- The subscription occasionally delivers an event twice, and then the plan changes.

Fix the causes so that a plan rebuilt with or without a snapshot is always the same as the live plan, and make
`CourtSchedule` and `EventStore` follow all rules in their comments. Keep the public interfaces. The tests in `tests/`
must keep passing.
