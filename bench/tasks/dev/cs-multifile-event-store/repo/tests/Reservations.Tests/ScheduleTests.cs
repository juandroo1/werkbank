using Xunit;

namespace Reservations.Tests;

public class ScheduleTests
{
    private static readonly DateOnly Day = new(2026, 6, 6);

    [Fact]
    public void Bookings_and_cancellations()
    {
        var store = new EventStore();
        var anna = Guid.NewGuid();
        var beat = Guid.NewGuid();
        store.Append(anna, 0, new CourtBooked(anna, "Anna", new Slot(1, Day, 9)));
        store.Append(beat, 0, new CourtBooked(beat, "Beat", new Slot(1, Day, 10)));
        store.Append(beat, 1, new BookingCancelled(beat));

        var schedule = CourtSchedule.Rebuild(store, null);
        Assert.Equal(anna, schedule.HolderOf(new Slot(1, Day, 9)));
        Assert.Null(schedule.HolderOf(new Slot(1, Day, 10)));
        Assert.Equal(3, schedule.Position);
    }

    [Fact]
    public void Rebuild_from_the_nightly_snapshot()
    {
        var store = new EventStore();
        var live = new CourtSchedule();
        void Append(Guid stream, int version, IEvent data)
        {
            store.Append(stream, version, data);
            foreach (var stored in store.ReadAll(live.Position))
            {
                live.Apply(stored);
            }
        }

        var anna = Guid.NewGuid();
        var beat = Guid.NewGuid();
        Append(anna, 0, new CourtBooked(anna, "Anna", new Slot(1, Day, 9)));
        var snapshot = live.TakeSnapshot();
        Append(beat, 0, new CourtBooked(beat, "Beat", new Slot(2, Day, 9)));

        var rebuilt = CourtSchedule.Rebuild(store, snapshot);
        Assert.Equal(live.SlotsOf("Beat"), rebuilt.SlotsOf("Beat"));
        Assert.Empty(rebuilt.Rejected);
    }
}
