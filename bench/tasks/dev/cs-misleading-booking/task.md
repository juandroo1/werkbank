# Bookings are sometimes rejected although the course is open

Participants report that the booking page sometimes says "booking closed" for courses that are clearly still open.
Example from support: on Monday at 09:30 a booking for the yoga course on Tuesday at 11:00 was rejected, while a
booking for the same course on Tuesday at 12:00 went through.

Support thinks it is the server clock: the server runs in UTC, the studio in Bern, and it seems to happen more often
around the switch to summer time. See also the note in `BookingService`.

The rule is: a course can be booked from 30 days before its start until 2 hours before its start, both limits
included. Fix the bug in `src/Courses` and keep the public interface. Tests run with `dotnet test`.
