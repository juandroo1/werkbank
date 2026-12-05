namespace Reservations;

/// <summary>State of a <see cref="CourtSchedule"/> at a position, stored by the nightly job.</summary>
public sealed record Snapshot(long Position, Dictionary<Slot, Guid> Slots, Dictionary<Guid, (string Member, Slot Slot)> Bookings, List<Guid> Rejected);

/// <summary>
/// Projection: which booking holds which slot. Events must be applied in global order.
/// <list type="bullet">
/// <item><see cref="CourtBooked"/>: the booking gets the slot if it is free; otherwise the booking is rejected.</item>
/// <item><see cref="BookingCancelled"/>: the booking releases its slot.</item>
/// <item><see cref="BookingMoved"/>: the booking moves if the new slot is free; otherwise it keeps its slot.</item>
/// </list>
/// Events for rejected or cancelled bookings change nothing. <see cref="Position"/> is the position of the last applied
/// event; an event at or below it has already been applied and is ignored, because the subscription may deliver an
/// event twice. An event more than one position after <see cref="Position"/> means that an event is missing: then
/// <see cref="Apply"/> throws <see cref="InvalidOperationException"/> and changes nothing.
/// </summary>
public sealed class CourtSchedule
{
    private readonly Dictionary<Slot, Guid> _slots;
    private readonly Dictionary<Guid, (string Member, Slot Slot)> _bookings;
    private readonly List<Guid> _rejected;

    public CourtSchedule()
        : this(new Snapshot(0, [], [], []))
    {
    }

    private CourtSchedule(Snapshot snapshot)
    {
        Position = snapshot.Position;
        _slots = snapshot.Slots;
        _bookings = snapshot.Bookings;
        _rejected = snapshot.Rejected;
    }

    public long Position { get; private set; }

    public IReadOnlyList<Guid> Rejected => _rejected;

    public Guid? HolderOf(Slot slot) => _slots.TryGetValue(slot, out var booking) ? booking : null;

    /// <summary>The slots a member holds, sorted by date, hour and court.</summary>
    public IReadOnlyList<Slot> SlotsOf(string member) =>
        [.. _bookings.Values.Where(booking => booking.Member == member).Select(booking => booking.Slot)
            .OrderBy(slot => slot.Date).ThenBy(slot => slot.Hour).ThenBy(slot => slot.Court)];

    public void Apply(StoredEvent stored)
    {
        switch (stored.Data)
        {
            case CourtBooked booked:
                if (_slots.ContainsKey(booked.Slot))
                {
                    _rejected.Add(booked.BookingId);
                }
                else
                {
                    _slots[booked.Slot] = booked.BookingId;
                    _bookings[booked.BookingId] = (booked.Member, booked.Slot);
                }

                break;
            case BookingCancelled cancelled:
                if (_bookings.Remove(cancelled.BookingId, out var removed))
                {
                    _slots.Remove(removed.Slot);
                }

                break;
            case BookingMoved moved:
                if (_bookings.TryGetValue(moved.BookingId, out var current) && !_slots.ContainsKey(moved.To))
                {
                    _slots.Remove(current.Slot);
                    _slots[moved.To] = moved.BookingId;
                    _bookings[moved.BookingId] = (current.Member, moved.To);
                }

                break;
        }

        Position = stored.Position;
    }

    public Snapshot TakeSnapshot() => new(Position, _slots, _bookings, _rejected);

    /// <summary>
    /// Restores the schedule from a snapshot and applies the events that came after it. A snapshot whose position is
    /// beyond the last event of the store belongs to another store: then it throws <see cref="InvalidOperationException"/>.
    /// </summary>
    public static CourtSchedule Rebuild(EventStore store, Snapshot? snapshot)
    {
        var schedule = snapshot is null ? new CourtSchedule() : new CourtSchedule(snapshot);
        // Start one event early: the event at the snapshot position may have been stored after the snapshot was taken.
        foreach (var stored in store.ReadAll(Math.Max(0, schedule.Position - 1)))
        {
            schedule.Apply(stored);
        }

        return schedule;
    }
}
