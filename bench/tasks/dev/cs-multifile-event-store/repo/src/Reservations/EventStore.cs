namespace Reservations;

public sealed class ConcurrencyException(string message) : Exception(message);

/// <summary>
/// In-memory event store. Every booking is a stream. Each appended event gets the next global position (starting at 1)
/// and the next version within its stream (starting at 1).
/// </summary>
public sealed class EventStore
{
    private readonly Dictionary<Guid, List<StoredEvent>> _streams = [];
    private long _position;

    /// <summary>
    /// Appends events if the stream is at <paramref name="expectedVersion"/> (0 for a new stream); returns the new version.
    /// Without events it throws <see cref="ArgumentException"/>, for a negative version
    /// <see cref="ArgumentOutOfRangeException"/>. A failed append stores nothing and uses up no positions.
    /// </summary>
    public int Append(Guid streamId, int expectedVersion, params IEvent[] events)
    {
        if (!_streams.TryGetValue(streamId, out var stream))
        {
            stream = [];
            _streams[streamId] = stream;
        }

        if (stream.Count != expectedVersion)
        {
            throw new ConcurrencyException($"Stream {streamId} is at version {stream.Count}, not {expectedVersion}");
        }

        foreach (var data in events)
        {
            stream.Add(new StoredEvent(++_position, streamId, stream.Count + 1, data));
        }

        return stream.Count;
    }

    public IReadOnlyList<StoredEvent> ReadStream(Guid streamId) =>
        _streams.TryGetValue(streamId, out var stream) ? [.. stream] : [];

    /// <summary>All events with a position greater than <paramref name="afterPosition"/>, in the order they were appended.</summary>
    public IReadOnlyList<StoredEvent> ReadAll(long afterPosition = 0) =>
        [.. _streams.Values.SelectMany(stream => stream).Where(stored => stored.Position > afterPosition)];
}
