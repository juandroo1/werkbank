namespace Reservations;

/// <summary>A court slot: one hour on one court.</summary>
public readonly record struct Slot(int Court, DateOnly Date, int Hour);

public interface IEvent;

public sealed record CourtBooked(Guid BookingId, string Member, Slot Slot) : IEvent;

public sealed record BookingCancelled(Guid BookingId) : IEvent;

public sealed record BookingMoved(Guid BookingId, Slot To) : IEvent;

/// <summary>An event as stored: <see cref="Position"/> is its place in the global order of all events (1, 2, 3, …).</summary>
public sealed record StoredEvent(long Position, Guid StreamId, int Version, IEvent Data);
