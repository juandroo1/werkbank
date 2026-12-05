using Xunit;

namespace Throttling.Tests;

public class TokenBucketTests
{
    /// <summary>A clock that only moves when the test says so; both time sources agree.</summary>
    private sealed class ManualTime : TimeProvider
    {
        private long _ticks = TimeSpan.FromDays(20000).Ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);

        public override long GetTimestamp() => Interlocked.Read(ref _ticks);

        public void Advance(TimeSpan by) => Interlocked.Add(ref _ticks, by.Ticks);
    }

    private readonly ManualTime _time = new();

    [Fact]
    public void Starts_full()
    {
        var bucket = new TokenBucket(5, 1, _time);
        Assert.Equal(5, bucket.Available, 6);
        Assert.Equal(TimeSpan.Zero, bucket.TimeUntil(5));
    }

    [Fact]
    public void Takes_tokens_while_there_are_enough()
    {
        var bucket = new TokenBucket(3, 1, _time);
        Assert.True(bucket.TryTake());
        Assert.True(bucket.TryTake(2));
        Assert.False(bucket.TryTake());
        Assert.Equal(0, bucket.Available, 6);
    }

    [Fact]
    public void A_failed_take_takes_nothing()
    {
        var bucket = new TokenBucket(10, 1, _time);
        Assert.True(bucket.TryTake(7));
        Assert.False(bucket.TryTake(4));
        Assert.Equal(3, bucket.Available, 6);
        Assert.True(bucket.TryTake(3));
    }

    [Fact]
    public void Refills_continuously_with_fractions()
    {
        var bucket = new TokenBucket(10, 2, _time);
        Assert.True(bucket.TryTake(10));
        _time.Advance(TimeSpan.FromMilliseconds(250));
        Assert.Equal(0.5, bucket.Available, 6);
        Assert.False(bucket.TryTake());
        _time.Advance(TimeSpan.FromMilliseconds(250));
        Assert.True(bucket.TryTake());
        Assert.Equal(0, bucket.Available, 6);
    }

    [Fact]
    public void Refill_stops_at_capacity()
    {
        var bucket = new TokenBucket(4, 100, _time);
        Assert.True(bucket.TryTake(4));
        _time.Advance(TimeSpan.FromHours(1));
        Assert.Equal(4, bucket.Available, 6);
        Assert.True(bucket.TryTake(4));
        Assert.False(bucket.TryTake(1));
    }

    [Fact]
    public void Time_until_tokens_are_back()
    {
        var bucket = new TokenBucket(6, 0.5, _time);
        Assert.True(bucket.TryTake(6));
        Assert.Equal(TimeSpan.FromSeconds(2), bucket.TimeUntil(1));
        Assert.Equal(TimeSpan.FromSeconds(12), bucket.TimeUntil(6));
        _time.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(TimeSpan.FromSeconds(1), bucket.TimeUntil(2));
        Assert.Equal(TimeSpan.Zero, bucket.TimeUntil(1));
    }

    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(-1, 1.0)]
    [InlineData(5, 0.0)]
    [InlineData(5, -2.0)]
    [InlineData(5, double.NaN)]
    [InlineData(5, double.PositiveInfinity)]
    public void Invalid_settings(int capacity, double refill)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TokenBucket(capacity, refill, _time));
    }

    [Fact]
    public void Invalid_counts_and_missing_clock()
    {
        var bucket = new TokenBucket(5, 1, _time);
        Assert.Throws<ArgumentOutOfRangeException>(() => bucket.TryTake(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => bucket.TryTake(6));
        Assert.Throws<ArgumentOutOfRangeException>(() => bucket.TimeUntil(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => bucket.TimeUntil(6));
        Assert.Throws<ArgumentNullException>(() => new TokenBucket(5, 1, null!));
        Assert.Equal(5, bucket.Available, 6);
    }

    [Fact]
    public void Several_threads_never_take_more_than_there_is()
    {
        var bucket = new TokenBucket(1000, 1, _time);
        var taken = 0;
        Parallel.For(0, 4000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, _ =>
        {
            if (bucket.TryTake())
            {
                Interlocked.Increment(ref taken);
            }
        });
        Assert.Equal(1000, taken);
    }

    [Fact]
    public void Works_behind_the_gate()
    {
        var gate = new ApiGate(_ => new TokenBucket(2, 1, _time));
        Assert.True(gate.Request("app").Allowed);
        Assert.True(gate.Request("app").Allowed);
        var rejected = gate.Request("app");
        Assert.False(rejected.Allowed);
        Assert.Equal(TimeSpan.FromSeconds(1), rejected.RetryAfter);
    }
}
