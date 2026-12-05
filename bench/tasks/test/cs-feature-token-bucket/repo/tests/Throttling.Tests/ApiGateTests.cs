using Xunit;

namespace Throttling.Tests;

public class ApiGateTests
{
    private sealed class Counter : IRateLimit
    {
        private int _left;

        public Counter(int left)
        {
            _left = left;
        }

        public bool TryTake(int count)
        {
            if (_left < count)
            {
                return false;
            }

            _left -= count;
            return true;
        }

        public TimeSpan TimeUntil(int count) => TimeSpan.FromSeconds(count);
    }

    [Fact]
    public void Each_client_has_its_own_budget()
    {
        var gate = new ApiGate(_ => new Counter(2));
        Assert.True(gate.Request("a").Allowed);
        Assert.True(gate.Request("a").Allowed);
        var third = gate.Request("a");
        Assert.False(third.Allowed);
        Assert.Equal(TimeSpan.FromSeconds(1), third.RetryAfter);
        Assert.True(gate.Request("b").Allowed);
    }
}
