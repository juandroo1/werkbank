namespace Throttling;

/// <summary>The result of a request at the gate: allowed, or rejected with the time to wait.</summary>
public sealed record GateResult(bool Allowed, TimeSpan RetryAfter);

/// <summary>Lets requests of a client through while its budget lasts. One budget per client key.</summary>
public sealed class ApiGate
{
    private readonly Func<string, IRateLimit> _create;
    private readonly Dictionary<string, IRateLimit> _limits = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();

    public ApiGate(Func<string, IRateLimit> create)
    {
        _create = create;
    }

    public GateResult Request(string client, int cost = 1)
    {
        IRateLimit? limit;
        lock (_lock)
        {
            if (!_limits.TryGetValue(client, out limit))
            {
                limit = _create(client);
                _limits[client] = limit;
            }
        }

        return limit.TryTake(cost) ? new GateResult(true, TimeSpan.Zero) : new GateResult(false, limit.TimeUntil(cost));
    }
}

/// <summary>A budget of requests.</summary>
public interface IRateLimit
{
    bool TryTake(int count);

    TimeSpan TimeUntil(int count);
}
