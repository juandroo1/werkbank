namespace Timetable.Core;

/// <summary>A departure at a stop; <see cref="Time"/> is the local time.</summary>
public sealed record Departure(string Line, string Destination, TimeOnly Time, Platform? Platform = null)
{
    public override string ToString() =>
        Platform is null ? $"{Line} {Destination} {Time:HH:mm}" : $"{Line} {Destination} {Time:HH:mm} ({Platform})";
}
