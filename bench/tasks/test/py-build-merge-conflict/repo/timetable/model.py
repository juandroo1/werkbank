"""The departure of a train, tram or bus at a stop."""

import datetime
from dataclasses import dataclass


@dataclass(frozen=True)
class Departure:
    line: str
    destination: str
<<<<<<< HEAD
    departure: datetime.time
=======
    dep_time: datetime.time
    platform: str | None = None
>>>>>>> platforms

    def minutes_after(self, now: datetime.time) -> int:
        """Minutes from `now` until the departure, within the same day."""
<<<<<<< HEAD
        return (self.departure.hour * 60 + self.departure.minute) - (now.hour * 60 + now.minute)
=======
        return (self.dep_time.hour * 60 + self.dep_time.minute) - (now.hour * 60 + now.minute)
>>>>>>> platforms
