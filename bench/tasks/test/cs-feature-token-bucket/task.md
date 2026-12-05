# Rate limiting for the timetable API

The public timetable API is flooded by a few clients. Please add a token bucket to the library `src/Throttling`, in
namespace `Throttling`:

```csharp
public sealed class TokenBucket : IRateLimit
{
    public TokenBucket(int capacity, double refillPerSecond, TimeProvider time);
    public double Available { get; }
    public bool TryTake(int count = 1);
    public TimeSpan TimeUntil(int count = 1);
}
```

Rules:

- The bucket starts full with `capacity` tokens. Tokens come back continuously at `refillPerSecond` per second
  (also fractions of a token), up to `capacity`.
- `Available` is the number of tokens now, including fractions.
- `TryTake(count)` takes `count` tokens and returns true if there are enough; otherwise it takes nothing and returns
  false.
- `TimeUntil(count)` is how long until `count` tokens are available, `TimeSpan.Zero` if they are available now.
- The time comes only from `time` (`GetUtcNow()` or `GetTimestamp()`), so tests can control it.
- `capacity` below 1, a `refillPerSecond` that is not positive or not finite, and a `count` below 1 or above
  `capacity` throw an `ArgumentOutOfRangeException`. A `null` time provider throws an `ArgumentNullException`.
- The bucket is safe to use from several threads at once.

`IRateLimit` and `ApiGate` are already in the library; the gate will use the bucket. Tests run with `dotnet test`.
