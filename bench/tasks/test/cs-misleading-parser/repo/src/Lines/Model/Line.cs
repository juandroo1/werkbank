namespace Lines.Model;

public enum Mode
{
    Bus,
    Tram,
    Train,
}

/// <summary>A call of a line at a stop; <see cref="Minute"/> is the time from the first stop, if the file gives it.</summary>
public sealed record StopCall(string Stop, int? Minute);

/// <summary>A line of the network with its stops in order.</summary>
public sealed record Line(string Id, string Name, string Operator, Mode Mode, IReadOnlyList<StopCall> Stops);
