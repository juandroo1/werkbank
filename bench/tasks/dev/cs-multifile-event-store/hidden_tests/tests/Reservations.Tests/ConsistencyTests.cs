using Xunit;

namespace Reservations.Tests;

public class ConsistencyTests
{
    private static readonly DateOnly Day = new(2026, 6, 6);
    private static readonly Slot NineOnOne = new(1, Day, 9);
    private static readonly Slot NineOnTwo = new(2, Day, 9);
    private static readonly Slot TenOnOne = new(1, Day, 10);

    private sealed class Club
    {
        public EventStore Store { get; } = new();

        public CourtSchedule Live { get; } = new();

        public void Append(Guid stream, int version, IEvent data)
        {
            Store.Append(stream, version, data);
            foreach (var stored in Store.ReadAll(Live.Position))
            {
                Live.Apply(stored);
            }
        }
    }

    private static void AssertSame(CourtSchedule expected, CourtSchedule actual)
    {
        Assert.Equal(expected.Position, actual.Position);
        Assert.Equal(expected.Rejected.OrderBy(id => id), actual.Rejected.OrderBy(id => id));
        foreach (var slot in new[] { NineOnOne, NineOnTwo, TenOnOne, new Slot(3, Day, 18) })
        {
            Assert.Equal(expected.HolderOf(slot), actual.HolderOf(slot));
        }

        foreach (var member in new[] { "Anna", "Beat", "Carla" })
        {
            Assert.Equal(expected.SlotsOf(member), actual.SlotsOf(member));
        }
    }

    [Fact]
    public void ReadAll_follows_the_global_order()
    {
        var store = new EventStore();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        store.Append(a, 0, new CourtBooked(a, "Anna", NineOnOne));
        store.Append(b, 0, new CourtBooked(b, "Beat", NineOnTwo));
        store.Append(a, 1, new BookingMoved(a, TenOnOne));
        Assert.Equal([1L, 2L, 3L], store.ReadAll().Select(stored => stored.Position));
        Assert.Equal([2L, 3L], store.ReadAll(1).Select(stored => stored.Position));
        Assert.Equal([1, 2], store.ReadStream(a).Select(stored => stored.Version));
        Assert.Throws<ConcurrencyException>(() => store.Append(a, 1, new BookingCancelled(a)));
    }

    [Fact]
    public void The_earlier_request_gets_the_slot_also_after_a_rebuild()
    {
        var club = new Club();
        var anna = Guid.NewGuid();
        var beat = Guid.NewGuid();
        club.Append(anna, 0, new CourtBooked(anna, "Anna", TenOnOne));
        club.Append(beat, 0, new CourtBooked(beat, "Beat", NineOnOne));
        club.Append(anna, 1, new BookingMoved(anna, NineOnOne));

        Assert.Equal(beat, club.Live.HolderOf(NineOnOne));
        Assert.Equal(anna, club.Live.HolderOf(TenOnOne));
        var rebuilt = CourtSchedule.Rebuild(club.Store, null);
        Assert.Equal(beat, rebuilt.HolderOf(NineOnOne));
        AssertSame(club.Live, rebuilt);
    }

    [Fact]
    public void A_conflicting_booking_is_rejected_in_global_order()
    {
        var club = new Club();
        var anna = Guid.NewGuid();
        var beat = Guid.NewGuid();
        var carla = Guid.NewGuid();
        club.Append(anna, 0, new CourtBooked(anna, "Anna", TenOnOne));
        club.Append(carla, 0, new CourtBooked(carla, "Carla", NineOnTwo));
        club.Append(beat, 0, new CourtBooked(beat, "Beat", NineOnOne));
        club.Append(carla, 1, new BookingMoved(carla, NineOnOne));
        club.Append(anna, 1, new BookingCancelled(anna));
        club.Append(carla, 2, new BookingMoved(carla, TenOnOne));

        var rebuilt = CourtSchedule.Rebuild(club.Store, null);
        Assert.Equal(beat, rebuilt.HolderOf(NineOnOne));
        Assert.Equal(carla, rebuilt.HolderOf(TenOnOne));
        AssertSame(club.Live, rebuilt);
    }

    [Fact]
    public void An_event_delivered_twice_changes_nothing()
    {
        var store = new EventStore();
        var anna = Guid.NewGuid();
        var beat = Guid.NewGuid();
        store.Append(anna, 0, new CourtBooked(anna, "Anna", NineOnOne));
        store.Append(beat, 0, new CourtBooked(beat, "Beat", NineOnTwo));
        store.Append(beat, 1, new BookingCancelled(beat));
        var events = store.ReadAll();

        var schedule = new CourtSchedule();
        schedule.Apply(events[0]);
        schedule.Apply(events[0]);
        schedule.Apply(events[1]);
        schedule.Apply(events[2]);
        schedule.Apply(events[1]);
        schedule.Apply(events[0]);

        Assert.Empty(schedule.Rejected);
        Assert.Equal(anna, schedule.HolderOf(NineOnOne));
        Assert.Null(schedule.HolderOf(NineOnTwo));
        Assert.Equal(3, schedule.Position);
        AssertSame(CourtSchedule.Rebuild(store, null), schedule);
    }

    [Fact]
    public void A_snapshot_does_not_change_afterwards()
    {
        var club = new Club();
        var anna = Guid.NewGuid();
        var beat = Guid.NewGuid();
        club.Append(anna, 0, new CourtBooked(anna, "Anna", NineOnOne));
        var snapshot = club.Live.TakeSnapshot();
        club.Append(beat, 0, new CourtBooked(beat, "Beat", NineOnOne));
        club.Append(anna, 1, new BookingCancelled(anna));

        Assert.Equal(1, snapshot.Position);
        Assert.Equal(anna, snapshot.Slots[NineOnOne]);
        Assert.Single(snapshot.Bookings);
        Assert.Empty(snapshot.Rejected);
    }

    [Fact]
    public void Rebuilds_from_a_snapshot_match_the_live_plan()
    {
        var club = new Club();
        var anna = Guid.NewGuid();
        var beat = Guid.NewGuid();
        var carla = Guid.NewGuid();
        var second = Guid.NewGuid();
        club.Append(anna, 0, new CourtBooked(anna, "Anna", NineOnOne));
        club.Append(beat, 0, new CourtBooked(beat, "Beat", NineOnTwo));
        var snapshot = club.Live.TakeSnapshot();
        club.Append(carla, 0, new CourtBooked(carla, "Carla", NineOnOne));
        club.Append(anna, 1, new BookingCancelled(anna));
        club.Append(second, 0, new CourtBooked(second, "Anna", new Slot(3, Day, 18)));
        club.Append(beat, 1, new BookingMoved(beat, NineOnOne));

        var first = CourtSchedule.Rebuild(club.Store, snapshot);
        var again = CourtSchedule.Rebuild(club.Store, snapshot);
        AssertSame(club.Live, first);
        AssertSame(club.Live, again);
        Assert.Equal([new Slot(3, Day, 18)], first.SlotsOf("Anna"));
        Assert.Equal([carla], first.Rejected);
        Assert.Equal(beat, first.HolderOf(NineOnOne));

        first.Apply(club.Store.ReadAll()[0]);
        AssertSame(club.Live, first);
        AssertSame(club.Live, CourtSchedule.Rebuild(club.Store, snapshot));
    }

    [Fact]
    public void A_missing_event_is_noticed()
    {
        var store = new EventStore();
        var anna = Guid.NewGuid();
        var beat = Guid.NewGuid();
        store.Append(anna, 0, new CourtBooked(anna, "Anna", NineOnOne));
        store.Append(beat, 0, new CourtBooked(beat, "Beat", NineOnTwo));
        store.Append(anna, 1, new BookingMoved(anna, TenOnOne));
        var events = store.ReadAll();

        var schedule = new CourtSchedule();
        schedule.Apply(events[0]);
        Assert.Throws<InvalidOperationException>(() => schedule.Apply(events[2]));
        Assert.Equal(1, schedule.Position);
        Assert.Equal(anna, schedule.HolderOf(NineOnOne));
        Assert.Null(schedule.HolderOf(TenOnOne));
        schedule.Apply(events[1]);
        schedule.Apply(events[2]);
        AssertSame(CourtSchedule.Rebuild(store, null), schedule);
    }

    [Fact]
    public void A_snapshot_from_another_store_is_refused()
    {
        var club = new Club();
        var anna = Guid.NewGuid();
        var beat = Guid.NewGuid();
        club.Append(anna, 0, new CourtBooked(anna, "Anna", NineOnOne));
        club.Append(beat, 0, new CourtBooked(beat, "Beat", NineOnTwo));
        var snapshot = club.Live.TakeSnapshot();

        var other = new EventStore();
        var carla = Guid.NewGuid();
        other.Append(carla, 0, new CourtBooked(carla, "Carla", TenOnOne));
        Assert.Throws<InvalidOperationException>(() => CourtSchedule.Rebuild(other, snapshot));
        Assert.Throws<InvalidOperationException>(() => CourtSchedule.Rebuild(new EventStore(), snapshot));
        AssertSame(club.Live, CourtSchedule.Rebuild(club.Store, snapshot));
    }

    [Fact]
    public void A_failed_append_stores_nothing()
    {
        var store = new EventStore();
        var anna = Guid.NewGuid();
        var beat = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => store.Append(anna, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.Append(anna, -1, new CourtBooked(anna, "Anna", NineOnOne)));
        Assert.Throws<ConcurrencyException>(() => store.Append(anna, 1, new CourtBooked(anna, "Anna", NineOnOne)));
        Assert.Empty(store.ReadAll());
        Assert.Equal(1, store.Append(anna, 0, new CourtBooked(anna, "Anna", NineOnOne)));
        Assert.Throws<ConcurrencyException>(() => store.Append(anna, 0, new BookingCancelled(anna)));
        Assert.Equal(1, store.Append(beat, 0, new CourtBooked(beat, "Beat", NineOnTwo)));
        Assert.Equal([1L, 2L], store.ReadAll().Select(stored => stored.Position));
        Assert.Equal(2, store.Append(anna, 1, new BookingMoved(anna, TenOnOne), new BookingCancelled(anna)) - 1);
        Assert.Equal([1, 2, 3], store.ReadStream(anna).Select(stored => stored.Version));
        Assert.Equal([1L, 3L, 4L], store.ReadStream(anna).Select(stored => stored.Position));
    }
}
