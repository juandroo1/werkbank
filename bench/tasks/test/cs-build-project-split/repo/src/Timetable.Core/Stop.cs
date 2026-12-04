namespace Timetable.Core;

public sealed record Stop(string Id, string Name);

public sealed record Platform(string Name)
{
    public override string ToString() => $"Gleis {Name}";
}
