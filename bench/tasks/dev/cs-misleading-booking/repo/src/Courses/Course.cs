namespace Courses;

/// <summary>A course in the studio; <see cref="Start"/> is the local time in Bern with its offset.</summary>
public sealed record Course(string Id, string Title, DateTimeOffset Start, int Capacity);
